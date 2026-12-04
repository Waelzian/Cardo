-- Cardo 网关令牌热路径：Redis 优先、单飞续签、IdP resolve 兜底。
-- Phase 2 契约见 docs/重构-Phase2-网关令牌热路径契约.md。
local core = require("apisix.core")
local http = require("resty.http")
local redis = require("resty.redis")
local openssl_digest = require("resty.openssl.digest")
local ngx = ngx
local str_sub = string.sub
local str_lower = string.lower
local str_format = string.format
local str_gmatch = string.gmatch
local type = type
local tonumber = tonumber
local tostring = tostring
local ipairs = ipairs
local pcall = pcall
local unpack = unpack

local plugin_name = "cardo-auth"
local _M = {}
local TOKEN_FIELDS = {
    "jwt", "jwt_exp", "opaque_exp", "sub", "client_id", "resource", "scope", "sid", "ver",
}

local schema = {
    type = "object",
    properties = {
        redis = {
            type = "object",
            properties = {
                host = { type = "string" },
                port = { type = "integer", minimum = 1, maximum = 65535 },
                database = { type = "integer", minimum = 0 },
                password = { type = "string" },
                connect_timeout_ms = { type = "integer", minimum = 20, maximum = 5000 },
                read_timeout_ms = { type = "integer", minimum = 20, maximum = 5000 },
                key_prefix = { type = "string" },
            },
            required = { "host" },
        },
        idp = {
            type = "object",
            properties = {
                url = { type = "string" },
                service_token = { type = "string" },
                gateway_id = { type = "string" },
                connect_timeout_ms = { type = "integer", minimum = 20, maximum = 5000 },
                read_timeout_ms = { type = "integer", minimum = 20, maximum = 5000 },
                tls_verify = { type = "boolean" },
            },
            required = { "url", "service_token" },
        },
        resource = { type = "string" },
        method_scopes = {
            type = "object",
            additionalProperties = { type = "array", items = { type = "string" } },
        },
        refresh = {
            type = "object",
            properties = {
                leeway_seconds = { type = "integer", minimum = 0, maximum = 60 },
                lock_ttl_ms = { type = "integer", minimum = 100, maximum = 30000 },
                wait_ms = { type = "integer", minimum = 10, maximum = 1000 },
            },
        },
        breaker = {
            type = "object",
            properties = {
                failure_threshold = { type = "integer", minimum = 1, maximum = 100 },
                open_seconds = { type = "integer", minimum = 1, maximum = 300 },
            },
        },
        fallback = {
            type = "object",
            properties = {
                rate_per_second = { type = "integer", minimum = 1, maximum = 10000 },
            },
        },
    },
    required = { "redis", "idp", "resource" },
}

local WRITE_SCRIPT = [[
if redis.call('EXISTS', KEYS[2]) == 1 then
    return 0
end
local current = tonumber(redis.call('HGET', KEYS[1], 'ver') or '0')
local ver = tonumber(ARGV[9])
if ver >= current then
    redis.call('HSET', KEYS[1],
        'jwt', ARGV[1], 'jwt_exp', ARGV[2], 'opaque_exp', ARGV[3],
        'sub', ARGV[4], 'client_id', ARGV[5], 'resource', ARGV[6],
        'scope', ARGV[7], 'sid', ARGV[8], 'ver', ARGV[9],
        'updated_at', redis.call('TIME')[1])
    redis.call('EXPIREAT', KEYS[1], tonumber(ARGV[3]))
end
return 1
]]

local UNLOCK_SCRIPT = [[
if redis.call('GET', KEYS[1]) == ARGV[1] then
    return redis.call('DEL', KEYS[1])
end
return 0
]]

-- 进程内熔断、限流与指标句柄；每个 APISIX worker 独立。
local state = {
    failures = {},
    open_until = {},
    buckets = {},
    metrics = nil,
    metrics_failed = false,
}

local function get_metrics()
    if state.metrics or state.metrics_failed then
        return state.metrics
    end

    local ok, exporter = pcall(require, "apisix.plugins.prometheus.exporter")
    if not ok or type(exporter.get_prometheus) ~= "function" then
        state.metrics_failed = true
        return nil
    end

    local ok2, prom = pcall(exporter.get_prometheus)
    if not ok2 or not prom then
        state.metrics_failed = true
        return nil
    end

    local metrics = {}
    local ok3 = pcall(function()
        metrics.requests = prom:counter(
            "cardo_auth_requests_total",
            "cardo-auth decisions",
            { "gateway", "route", "plane", "result", "reason", "status" })
        metrics.redis_duration = prom:histogram(
            "cardo_auth_redis_duration_seconds",
            "Redis mapping lookup latency",
            { "gateway", "result" },
            { 0.001, 0.005, 0.01, 0.05, 0.1, 0.5 })
        metrics.resolve = prom:counter(
            "cardo_auth_resolve_total",
            "IdP resolve calls",
            { "gateway", "result", "trigger" })
        metrics.refresh = prom:counter(
            "cardo_auth_refresh_total",
            "single-flight refreshes",
            { "gateway", "result" })
        metrics.breaker_open = prom:counter(
            "cardo_auth_breaker_open_total",
            "Redis breaker openings",
            { "gateway" })
        metrics.mapping_write_failed = prom:counter(
            "cardo_auth_mapping_write_failed_total",
            "best-effort mapping writes that failed",
            { "gateway", "op" })
    end)

    if not ok3 then
        state.metrics_failed = true
        return nil
    end

    state.metrics = metrics
    return metrics
end

local function inc_metric(metric, labels)
    local metrics = get_metrics()
    if metrics and metrics[metric] then
        pcall(metrics[metric].inc, metrics[metric], 1, labels)
    end
end

local function observe_redis_duration(gateway, result, started)
    local metrics = get_metrics()
    if metrics and metrics.redis_duration then
        pcall(
            metrics.redis_duration.observe,
            metrics.redis_duration,
            ngx.now() - started,
            { gateway, result })
    end
end

local function record_decision(ctx, conf, result, reason, status, mapping, refresh, started)
    local gateway = conf.idp.gateway_id or ""
    local route = ctx.var.route_id or ""

    inc_metric("requests", { gateway, route, "cardo", result, reason, tostring(status) })

    ngx.ctx.cardo_auth = {
        event_type = result == "allow" and "auth.allowed" or "auth.denied",
        gateway_id = gateway,
        route_id = route,
        plane = "cardo",
        result = result,
        reason = reason,
        status = status,
        client_id = mapping and mapping.client_id or nil,
        sub = mapping and mapping.sub or nil,
        token_hash_prefix = ctx.cardo_token_hash_prefix,
        refresh = refresh,
        latency_ms = math.floor((ngx.now() - started) * 1000),
    }
end

local function respond_denied(ctx, conf, started, status, code, reason, www, refresh)
    if www then
        ngx.header["WWW-Authenticate"] = www
    end

    record_decision(ctx, conf, "deny", reason, status, nil, refresh, started)
    ngx.header["Content-Type"] = "application/json; charset=utf-8"
    ngx.header["Cache-Control"] = "no-store"

    local messages = {
        invalid_token = "访问令牌无效或已失效。",
        insufficient_scope = "令牌缺少必需的授权范围。",
        method_not_allowed = "该请求方法没有配置授权范围。",
        temporarily_unavailable = "身份服务暂不可用。",
    }

    return core.response.exit(status, {
        code = code,
        message = messages[code] or "请求被拒绝。",
    })
end

local function sha256_hex(value)
    local digest = openssl_digest.new("SHA256")
    if not digest then
        return nil
    end

    local raw = digest:final(value)
    if not raw then
        return nil
    end

    return (raw:gsub(".", function(ch)
        return str_format("%02x", string.byte(ch))
    end))
end

local function read_bearer()
    local header = ngx.req.get_headers()["Authorization"]
    if type(header) ~= "string" then
        return nil
    end

    if str_lower(str_sub(header, 1, 7)) ~= "bearer " then
        return nil
    end

    local token = str_sub(header, 8):gsub("^%s+", ""):gsub("%s+$", "")
    return token ~= "" and token or nil
end

local function connect_redis(conf)
    local red = redis:new()
    red:set_timeouts(
        conf.redis.connect_timeout_ms or 200,
        conf.redis.read_timeout_ms or 200,
        conf.redis.read_timeout_ms or 200)

    local ok, err = red:connect(conf.redis.host, conf.redis.port or 6379)
    if not ok then
        red:close()
        return nil, err
    end

    if conf.redis.password and conf.redis.password ~= "" then
        local auth, auth_err = red:auth(conf.redis.password)
        if not auth then
            red:close()
            return nil, auth_err
        end
    end

    local database = conf.redis.database or 0
    if database > 0 then
        local selected, select_err = red:select(database)
        if not selected then
            red:close()
            return nil, select_err
        end
    end

    return red
end

local function release_redis(red, keepalive)
    if keepalive then
        red:set_keepalive(10000, 100)
    else
        red:close()
    end
end

local function break_key(conf, token_hash)
    return (conf.redis.key_prefix or "cardo:tok:") .. token_hash
end

local function read_mapping(conf, token_hash)
    local red, err = connect_redis(conf)
    if not red then
        return nil, err
    end

    local key = break_key(conf, token_hash)
    local values, hmget_err = red:hmget(key, unpack(TOKEN_FIELDS))
    if not values then
        release_redis(red, false)
        return nil, hmget_err
    end

    local revoked, exists_err = red:exists(key .. ":rev")
    if revoked == nil then
        release_redis(red, false)
        return nil, exists_err
    end

    release_redis(red, true)

    local mapping = {}
    for i, name in ipairs(TOKEN_FIELDS) do
        local value = values[i]
        mapping[name] = (value == ngx.null) and nil or value
    end

    mapping.revoked = revoked == 1
    return mapping
end

local function write_mapping(conf, token_hash, resolved)
    local red, err = connect_redis(conf)
    if not red then
        return false, err
    end

    local ok, eval_err = red:eval(
        WRITE_SCRIPT,
        2,
        break_key(conf, token_hash),
        break_key(conf, token_hash) .. ":rev",
        resolved.internal_jwt,
        tostring(resolved.jwt_exp),
        tostring(resolved.opaque_exp),
        tostring(resolved.sub or ""),
        tostring(resolved.client_id or ""),
        tostring(resolved.resource or ""),
        tostring(resolved.scope or ""),
        tostring(resolved.sid or ""),
        tostring(resolved.ver or 0))

    release_redis(red, ok ~= nil)

    if not ok then
        return false, eval_err
    end

    if tonumber(ok) == 0 then
        return false, "revoked"
    end

    return true
end

local function try_lock(conf, token_hash)
    local red = connect_redis(conf)
    if not red then
        return false
    end

    local ok, err = red:set(
        break_key(conf, token_hash) .. ":lock",
        tostring(ngx.worker.pid()),
        "NX",
        "PX",
        conf.refresh.lock_ttl_ms or 3000)

    release_redis(red, ok ~= nil)
    return ok ~= nil, err
end

local function unlock(conf, token_hash)
    local red = connect_redis(conf)
    if not red then
        return
    end

    local ok = red:eval(
        UNLOCK_SCRIPT,
        1,
        break_key(conf, token_hash) .. ":lock",
        tostring(ngx.worker.pid()))

    release_redis(red, ok ~= nil)
end

local function call_resolve(conf, token_hash, force_refresh, ver)
    local httpc = http.new()
    httpc:set_timeouts(
        conf.idp.connect_timeout_ms or 500,
        conf.idp.read_timeout_ms or 1000,
        conf.idp.read_timeout_ms or 1000)

    local body = core.json.encode({
        token_hash = token_hash,
        force_refresh = force_refresh,
        ver = ver,
    })

    local res, err = httpc:request_uri(conf.idp.url, {
        method = "POST",
        body = body,
        headers = {
            ["Content-Type"] = "application/json",
            ["Authorization"] = "Bearer " .. conf.idp.service_token,
            ["X-Cardo-Gateway-Id"] = conf.idp.gateway_id or "",
        },
        ssl_verify = conf.idp.tls_verify ~= false,
    })

    if not res then
        return nil, err
    end

    local decoded_ok, decoded = pcall(core.json.decode, res.body)
    if not decoded_ok or type(decoded) ~= "table" then
        return nil, "invalid resolve response"
    end

    if res.status == 200 and decoded.active == true
        and type(decoded.internal_jwt) == "string" then
        return decoded
    end

    if decoded.active == false then
        return { inactive = true }
    end

    return nil, "resolve status " .. tostring(res.status)
end

local function breaker_is_open(gateway)
    local until_ = state.open_until[gateway]
    return until_ ~= nil and until_ > ngx.now()
end

local function note_redis_failure(conf)
    local gateway = conf.idp.gateway_id or ""
    local threshold = conf.breaker.failure_threshold or 5
    local failures = (state.failures[gateway] or 0) + 1
    state.failures[gateway] = failures

    if failures >= threshold then
        state.failures[gateway] = 0
        state.open_until[gateway] = ngx.now() + (conf.breaker.open_seconds or 5)
        inc_metric("breaker_open", { gateway })
    end
end

local function note_redis_success(conf)
    local gateway = conf.idp.gateway_id or ""
    state.failures[gateway] = 0
    state.open_until[gateway] = nil
end

local function allow_fallback(conf)
    local gateway = conf.idp.gateway_id or ""
    local rate = conf.fallback.rate_per_second or 50
    local now = ngx.now()
    local bucket = state.buckets[gateway]

    if not bucket then
        bucket = { tokens = rate, last = now }
        state.buckets[gateway] = bucket
    end

    bucket.tokens = math.min(rate, bucket.tokens + (now - bucket.last) * rate)
    bucket.last = now

    if bucket.tokens < 1 then
        return false
    end

    bucket.tokens = bucket.tokens - 1
    return true
end

local function from_resolve(resolved)
    return {
        jwt = resolved.internal_jwt,
        jwt_exp = resolved.jwt_exp,
        opaque_exp = resolved.opaque_exp,
        sub = resolved.sub,
        client_id = resolved.client_id,
        resource = resolved.resource,
        scope = resolved.scope,
        sid = resolved.sid,
        ver = resolved.ver,
    }
end

local function check_policy(conf, mapping, method)
    if mapping.resource ~= conf.resource then
        return "invalid_token"
    end

    local scopes = conf.method_scopes[method]
    if not scopes and method == "HEAD" then
        scopes = conf.method_scopes["GET"]
    end

    if not scopes then
        scopes = conf.method_scopes["*"]
    end

    if not scopes then
        return "method_not_allowed"
    end

    local granted = {}
    for scope in str_gmatch(mapping.scope or "", "%S+") do
        granted[scope] = true
    end

    local missing = {}
    for _, scope in ipairs(scopes) do
        if not granted[scope] then
            missing[#missing + 1] = scope
        end
    end

    if #missing > 0 then
        return "insufficient_scope", table.concat(missing, " ")
    end

    return nil
end

local function resolve_and_write(conf, token_hash, force_refresh, ver, trigger)
    local resolved, err = call_resolve(conf, token_hash, force_refresh, ver)
    local metrics = get_metrics()

    if not resolved then
        inc_metric("resolve", { conf.idp.gateway_id or "", "fail", trigger })
        return nil, err
    end

    if resolved.inactive then
        inc_metric("resolve", { conf.idp.gateway_id or "", "inactive", trigger })
        return { inactive = true }
    end

    inc_metric("resolve", { conf.idp.gateway_id or "", "ok", trigger })

    local written, write_err = write_mapping(conf, token_hash, resolved)
    if write_err == "revoked" then
        inc_metric("resolve", { conf.idp.gateway_id or "", "inactive", trigger })
        return { inactive = true }
    end

    if not written and metrics and metrics.mapping_write_failed then
        pcall(
            metrics.mapping_write_failed.inc,
            metrics.mapping_write_failed,
            1,
            { conf.idp.gateway_id or "", "resolve" })
    end

    return from_resolve(resolved)
end

function _M.access(conf, ctx)
    local started = ngx.now()
    local method = ngx.req.get_method()
    local gateway = conf.idp.gateway_id or ""
    local opaque = read_bearer()

    if not opaque then
        return respond_denied(
            ctx, conf, started, 401, "invalid_token", "missing_token",
            "Bearer error=\"invalid_token\"", "none")
    end

    local token_hash = sha256_hex(opaque)
    if not token_hash then
        return respond_denied(
            ctx, conf, started, 503, "temporarily_unavailable", "internal_error", nil, "none")
    end

    ctx.cardo_token_hash_prefix = str_sub(token_hash, 1, 8)

    local mapping
    local redis_ok = false
    local redis_started = ngx.now()

    if not breaker_is_open(gateway) then
        mapping = read_mapping(conf, token_hash)

        if mapping then
            redis_ok = true
            note_redis_success(conf)
            observe_redis_duration(gateway, "ok", redis_started)
        else
            observe_redis_duration(gateway, "error", redis_started)
            note_redis_failure(conf)
        end
    else
        observe_redis_duration(gateway, "breaker_open", redis_started)
    end

    if mapping and mapping.revoked then
        return respond_denied(
            ctx, conf, started, 401, "invalid_token", "revoked",
            "Bearer error=\"invalid_token\"", "hit")
    end

    local now = ngx.now()
    local leeway = conf.refresh.leeway_seconds or 10
    local jwt_exp = tonumber(mapping and mapping.jwt_exp) or 0
    local refresh_state = "hit"

    if mapping and jwt_exp > now + leeway then
        -- 热路径命中，不调用 IdP。
    elseif mapping and jwt_exp > now then
        refresh_state = "refresh"

        if try_lock(conf, token_hash) then
            local resolved = resolve_and_write(conf, token_hash, true, tonumber(mapping.ver), "refresh")
            unlock(conf, token_hash)

            if resolved and resolved.inactive then
                return respond_denied(
                    ctx, conf, started, 401, "invalid_token", "revoked",
                    "Bearer error=\"invalid_token\"", refresh_state)
            end

            if resolved then
                mapping = resolved
                refresh_state = "refreshed"
                inc_metric("refresh", { gateway, "ok" })
            else
                inc_metric("refresh", { gateway, "fail" })
            end
        else
            ngx.sleep((conf.refresh.wait_ms or 100) / 1000)
            local reread = read_mapping(conf, token_hash)
            if reread and tonumber(reread.jwt_exp) and tonumber(reread.jwt_exp) > ngx.now() then
                mapping = reread
                refresh_state = "locked"
                inc_metric("refresh", { gateway, "locked" })
            else
                inc_metric("refresh", { gateway, "wait_timeout" })
            end
        end
    else
        refresh_state = "miss"

        if not redis_ok and not allow_fallback(conf) then
            return respond_denied(
                ctx, conf, started, 503, "temporarily_unavailable", "fallback_limited",
                nil, refresh_state)
        end

        local resolved = resolve_and_write(
            conf,
            token_hash,
            false,
            nil,
            redis_ok and "miss" or "fallback")

        if resolved and resolved.inactive then
            return respond_denied(
                ctx, conf, started, 401, "invalid_token", "invalid_token",
                "Bearer error=\"invalid_token\"", refresh_state)
        end

        if not resolved then
            return respond_denied(
                ctx, conf, started, 503, "temporarily_unavailable", "idp_unavailable",
                nil, refresh_state)
        end

        mapping = resolved
    end

    if not mapping or not mapping.jwt then
        return respond_denied(
            ctx, conf, started, 503, "temporarily_unavailable", "jwt_unavailable",
            nil, refresh_state)
    end

    if tonumber(mapping.jwt_exp) and tonumber(mapping.jwt_exp) <= ngx.now() then
        return respond_denied(
            ctx, conf, started, 503, "temporarily_unavailable", "jwt_expired",
            nil, refresh_state)
    end

    local reason, missing = check_policy(conf, mapping, method)
    if reason == "invalid_token" then
        return respond_denied(
            ctx, conf, started, 401, "invalid_token", reason,
            "Bearer error=\"invalid_token\"", refresh_state)
    end

    if reason == "method_not_allowed" then
        return respond_denied(
            ctx, conf, started, 403, "method_not_allowed", reason,
            "Bearer error=\"insufficient_scope\"", refresh_state)
    end

    if reason == "insufficient_scope" then
        return respond_denied(
            ctx, conf, started, 403, "insufficient_scope", reason,
            "Bearer error=\"insufficient_scope\", scope=\"" .. (missing or "") .. "\"",
            refresh_state)
    end

    ngx.req.set_header("Authorization", "Bearer " .. mapping.jwt)
    record_decision(ctx, conf, "allow", "ok", 200, mapping, refresh_state, started)
    return nil
end

function _M.check_schema(conf)
    local ok, err = core.schema.check(schema, conf)
    if not ok then
        return false, err
    end

    if (conf.refresh and conf.refresh.leeway_seconds or 0) < 0 then
        return false, "refresh.leeway_seconds must be non-negative"
    end

    return true
end

-- 通过 public-api 暴露 cardo-auth 指标；仅本机/受信运维面挂载该路由。
function _M.api()
    return {
        {
            methods = { "GET" },
            uri = "/apisix/plugin-api/cardo-auth/metrics",
            handler = function()
                local ok, exporter = pcall(require, "apisix.plugins.prometheus.exporter")
                if not ok then
                    return 404, "metrics exporter unavailable"
                end

                local ok2, data = pcall(exporter.metric_data)
                if not ok2 then
                    return 500, "metrics unavailable"
                end

                ngx.header["Content-Type"] = "text/plain; version=0.0.4; charset=utf-8"
                return 200, table.concat(data)
            end,
        },
    }
end

return {
    version = 0.1,
    priority = 1009,
    name = plugin_name,
    schema = schema,
    access = _M.access,
    check_schema = _M.check_schema,
    api = _M.api,
}
