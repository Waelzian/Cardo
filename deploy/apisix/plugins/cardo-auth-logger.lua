-- Cardo 网关日志适配器：log 阶段采样/抑制/批量投递 ClickHouse。
-- 审计表只读 ngx.ctx.cardo_auth 与请求状态；不记录令牌、Authorization、Cookie 或完整 IP。
-- 实时流表（gateway_access_stream，24h TTL）单独记录 real-ip 后的客户端地址，用于大屏飞线与拉黑；
-- 见 docs/adr/0050-realtime-traffic-map.md。
local core = require("apisix.core")
local http = require("resty.http")
local ngx = ngx
local math = math
local os = os
local string = string
local table = table
local tonumber = tonumber
local tostring = tostring
local ipairs = ipairs
local pairs = pairs
local pcall = pcall

local plugin_name = "cardo-auth-logger"
local _M = {}

local DEFAULT_REASON_RATES = {
    missing_token = 0.01,
    invalid_token = 0.01,
    insufficient_scope = 0.10,
    method_not_allowed = 0.10,
    revoked = 0.10,
}

local schema = {
    type = "object",
    properties = {
        gateway_id = { type = "string" },
        gateway_ref = { type = "string" },
        sink = {
            type = "object",
            properties = {
                provider = { type = "string", enum = { "clickhouse", "observer" } },
                url = { type = "string" },
                token = { type = "string" },
                database = { type = "string" },
                table = { type = "string" },
                username = { type = "string" },
                password = { type = "string" },
            },
            required = { "url" },
        },
        sample = {
            type = "object",
            properties = {
                allow = { type = "number", minimum = 0, maximum = 1 },
                denied = { type = "number", minimum = 0, maximum = 1 },
                first_n = { type = "integer", minimum = 0, maximum = 1000 },
                window_seconds = { type = "integer", minimum = 1, maximum = 3600 },
                bucket_per_second = { type = "integer", minimum = 1, maximum = 100000 },
                reasons = { type = "object", additionalProperties = { type = "number", minimum = 0, maximum = 1 } },
            },
        },
        batch = {
            type = "object",
            properties = {
                size = { type = "integer", minimum = 1, maximum = 10000 },
                flush_interval_ms = { type = "integer", minimum = 100, maximum = 60000 },
                max_buffer = { type = "integer", minimum = 1, maximum = 100000 },
            },
        },
        stream = {
            type = "object",
            properties = {
                enabled = { type = "boolean" },
                table = { type = "string" },
                sample_allow = { type = "number", minimum = 0, maximum = 1 },
                batch = {
                    type = "object",
                    properties = {
                        size = { type = "integer", minimum = 1, maximum = 10000 },
                        flush_interval_ms = { type = "integer", minimum = 100, maximum = 60000 },
                        max_buffer = { type = "integer", minimum = 1, maximum = 100000 },
                    },
                },
            },
        },
        timeouts = {
            type = "object",
            properties = {
                connect_ms = { type = "integer", minimum = 20, maximum = 5000 },
                read_ms = { type = "integer", minimum = 20, maximum = 5000 },
            },
        },
        always_reasons = { type = "array", items = { type = "string" } },
    },
    required = { "sink" },
}

-- 每个 worker 独立：窗口计数、令牌桶、缓冲与指标句柄。
local state = {
    windows = {},
    buckets = {},
    buffers = {},
    flushing = {},
    timer_started = false,
    metrics = nil,
    metrics_failed = false,
    last_gc = 0,
    sequence = 0,
    window_size = 0,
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
        metrics.suppressed = prom:counter(
            "cardo_auth_suppressed_total",
            "cardo-auth log events suppressed by the sampler",
            { "gateway", "reason" })
        metrics.dropped = prom:counter(
            "cardo_auth_log_dropped_total",
            "cardo-auth log events dropped by the pipeline",
            { "gateway" })
    end)

    if not ok3 then
        state.metrics_failed = true
        return nil
    end

    state.metrics = metrics
    return metrics
end

local function inc_metric(name, labels)
    local metrics = get_metrics()
    if metrics and metrics[name] then
        pcall(metrics[name].inc, metrics[name], 1, labels)
    end
end

local function add_metric(name, labels, value)
    local metrics = get_metrics()
    if metrics and metrics[name] then
        pcall(metrics[name].inc, metrics[name], value, labels)
    end
end

local function now_iso()
    local now = ngx.now()
    local seconds = math.floor(now)
    local millis = math.floor((now - seconds) * 1000)
    return os.date("!%Y-%m-%d %H:%M:%S", seconds) .. string.format(".%03d", millis)
end

local function new_id()
    state.sequence = state.sequence + 1
    return ngx.md5(
        tostring(ngx.now())
        .. ":"
        .. tostring(ngx.worker.pid())
        .. ":"
        .. tostring(state.sequence)
        .. ":"
        .. tostring(math.random(1, 2147483647)))
end

local function should_always(reason, status, always)
    if status >= 500 then
        return true
    end

    for _, value in ipairs(always or {}) do
        if value == reason then
            return true
        end
    end

    return false
end

local function reason_rate(conf, reason)
    local overrides = conf.sample and conf.sample.reasons
    if overrides and overrides[reason] then
        return overrides[reason]
    end

    if DEFAULT_REASON_RATES[reason] then
        return DEFAULT_REASON_RATES[reason]
    end

    return conf.sample and conf.sample.denied or 0.05
end

local function allow_token(conf, key)
    local rate = (conf.sample and conf.sample.bucket_per_second) or 20
    local now = ngx.now()
    local bucket = state.buckets[key]

    if not bucket then
        bucket = { tokens = rate, last = now }
        state.buckets[key] = bucket
    end

    bucket.tokens = math.min(rate, bucket.tokens + (now - bucket.last) * rate)
    bucket.last = now

    if bucket.tokens < 1 then
        return false
    end

    bucket.tokens = bucket.tokens - 1
    return true
end

local function gc_state(window_seconds)
    local now = ngx.now()
    if now - state.last_gc < 60 then
        return
    end

    state.last_gc = now

    if state.window_size > 10000 then
        state.windows = {}
        state.buckets = {}
        state.window_size = 0
        return
    end

    local stale = {}
    for key, window in pairs(state.windows) do
        if now - window.start > window_seconds * 2 then
            stale[#stale + 1] = key
        end
    end

    for _, key in ipairs(stale) do
        state.windows[key] = nil
        state.window_size = state.window_size - 1
    end

    stale = {}
    for key, bucket in pairs(state.buckets) do
        if now - bucket.last > 300 then
            stale[#stale + 1] = key
        end
    end

    for _, key in ipairs(stale) do
        state.buckets[key] = nil
    end
end

local function sink_url(conf, table_name, kind)
    local sink = conf.sink
    local base = string.gsub(sink.url, "/+$", "")
    if sink.provider == "observer" then
        if kind == "stream" then
            return base .. "/ingest/gateway/stream"
        end
        return base .. "/ingest/gateway/logs"
    end
    local query = "INSERT INTO " .. (sink.database or "cardo") .. "."
        .. table_name .. " FORMAT JSONEachRow"
    return base .. "/?query=" .. ngx.escape_uri(query)
end

local function buffer_for(conf, kind, table_name, interval_ms)
    local url = sink_url(conf, table_name, kind)
    local buffer = state.buffers[url]

    if not buffer then
        buffer = {
            kind = kind,
            events = {},
            count = 0,
            sink = conf.sink,
            url = url,
            gateway_id = conf.gateway_id or "",
            connect_ms = (conf.timeouts and conf.timeouts.connect_ms) or 200,
            read_ms = (conf.timeouts and conf.timeouts.read_ms) or 500,
            interval = math.max(100, interval_ms or 2000) / 1000,
            next_flush = ngx.now() + math.max(100, interval_ms or 2000) / 1000,
        }
        state.buffers[url] = buffer
    end

    return buffer
end

local function flush_buffer(buffer)
    if state.flushing[buffer.url] or buffer.count == 0 then
        buffer.next_flush = ngx.now() + buffer.interval
        return
    end

    state.flushing[buffer.url] = true
    local events = buffer.events
    local count = buffer.count
    buffer.events = {}
    buffer.count = 0
    buffer.next_flush = ngx.now() + buffer.interval

    local httpc = http.new()
    httpc:set_timeouts(buffer.connect_ms, buffer.read_ms, buffer.read_ms)

    local headers = { ["Content-Type"] = "application/x-ndjson" }
    if buffer.sink.provider == "observer" then
        if buffer.sink.token and buffer.sink.token ~= "" then
            headers["Authorization"] = "Bearer " .. buffer.sink.token
        end
    else
        if buffer.sink.username and buffer.sink.username ~= "" then
            headers["X-ClickHouse-User"] = buffer.sink.username
        end
        if buffer.sink.password and buffer.sink.password ~= "" then
            headers["X-ClickHouse-Key"] = buffer.sink.password
        end
    end

    local res, err = httpc:request_uri(buffer.url, {
        method = "POST",
        body = table.concat(events, "\n"),
        headers = headers,
        ssl_verify = false,
        keepalive_timeout = 10000,
        keepalive_pool = 20,
    })

    if not res or res.status < 200 or res.status >= 300 then
        add_metric("dropped", { buffer.gateway_id or "" }, count)
        core.log.warn("cardo-auth-logger flush failed: ", err or ("status " .. tostring(res and res.status)))
    end

    state.flushing[buffer.url] = nil
end

local function flush_all()
    local now = ngx.now()
    for _, buffer in pairs(state.buffers) do
        if now >= buffer.next_flush then
            pcall(flush_buffer, buffer)
        end
    end
end

local function ensure_timer(conf)
    if state.timer_started then
        return
    end

    state.timer_started = true
    local audit_ms = math.max(100, (conf.batch and conf.batch.flush_interval_ms) or 2000)
    local stream_enabled = conf.stream and conf.stream.enabled ~= false
    local stream_ms = stream_enabled
        and math.max(100, (conf.stream.batch and conf.stream.batch.flush_interval_ms) or 500)
        or audit_ms
    local interval = math.min(audit_ms, stream_ms) / 1000

    local function tick(premature)
        if premature then
            return
        end

        flush_all()

        local ok = ngx.timer.at(interval, tick)
        if not ok then
            state.timer_started = false
        end
    end

    local ok, err = ngx.timer.at(interval, tick)
    if not ok then
        state.timer_started = false
        core.log.warn("cardo-auth-logger timer failed: ", err)
    end
end

local function append_event(conf, event, stream)
    local table_name
    local batch
    local interval_ms

    if stream then
        local stream_conf = conf.stream or {}
        table_name = stream_conf.table or "gateway_access_stream"
        batch = stream_conf.batch or {}
        interval_ms = batch.flush_interval_ms or 500
    else
        table_name = conf.sink.table or "gateway_logs"
        batch = conf.batch or {}
        interval_ms = batch.flush_interval_ms or 2000
    end

    local max_buffer = batch.max_buffer or (stream and 2000 or 1000)
    local buffer = buffer_for(conf, stream and "stream" or "audit", table_name, interval_ms)

    buffer.events[#buffer.events + 1] = core.json.encode(event)
    buffer.count = buffer.count + 1

    if buffer.count > max_buffer then
        table.remove(buffer.events, 1)
        buffer.count = buffer.count - 1
        inc_metric("dropped", { conf.gateway_id or "" })
    end

    if buffer.count >= (batch.size or (stream and 200 or 100)) then
        ngx.timer.at(0, function(premature)
            if not premature then
                flush_buffer(buffer)
            end
        end)
    end
end

local function build_event(conf, ctx, sample_rate, window_count, suppressed)
    local auth = ngx.ctx.cardo_auth
    local status = tonumber(ngx.var.status) or 0
    local result
    local reason
    local event_type
    local plane

    if auth then
        result = auth.result or "deny"
        reason = auth.reason or "unknown"
        event_type = auth.event_type or "auth.denied"
        plane = auth.plane or "cardo"
    else
        result = status >= 400 and "deny" or "allow"
        reason = status >= 400 and "http_error" or "ok"
        event_type = status >= 400 and "access.denied" or "access.allowed"
        plane = "none"
    end

    local path = ngx.var.uri or ""
    if #path > 2000 then
        path = string.sub(path, 1, 2000)
    end

    local request_id = ngx.var.request_id
    if not request_id or request_id == "" then
        request_id = tostring(ngx.var.connection or "") .. "-" .. tostring(ngx.var.connection_requests or "")
    end

    return {
        id = new_id(),
        occurred_at = now_iso(),
        gateway_id = conf.gateway_id or (auth and auth.gateway_id) or "",
        route_id = (auth and auth.route_id) or ngx.var.route_id or "",
        event_type = event_type,
        plane = plane,
        result = result,
        reason = reason,
        status = status,
        method = ngx.req.get_method(),
        path = path,
        client_id = (auth and auth.client_id) or "",
        subject = (auth and auth.sub) or "",
        token_hash_prefix = (auth and auth.token_hash_prefix) or "",
        refresh = (auth and auth.refresh) or "",
        latency_ms = (auth and auth.latency_ms)
            or math.floor((tonumber(ngx.var.request_time) or 0) * 1000),
        sample_rate = sample_rate,
        window_count = window_count,
        suppressed = suppressed,
        request_id = request_id,
        coverage = "sampled",
        details = "",
    }
end

local function stream_rate(conf, status)
    -- 安全拦截与上游故障 100% 写入；正常流量按 stream.sample_allow 采样。
    if status == 401 or status == 403 or status == 429 or status >= 500 then
        return 1
    end

    return (conf.stream and conf.stream.sample_allow) or 1
end

local function build_stream_event(conf, status, sample_rate)
    local auth = ngx.ctx.cardo_auth
    local reason = (auth and auth.reason)
        or (status >= 400 and ("http_" .. status) or "ok")

    local path = ngx.var.uri or ""
    if #path > 2000 then
        path = string.sub(path, 1, 2000)
    end

    return {
        occurred_at = now_iso(),
        gateway_id = conf.gateway_ref or conf.gateway_id or "",
        route_id = (auth and auth.route_id) or ngx.var.route_id or "",
        client_ip = ngx.var.remote_addr or "",
        status = status,
        reject_reason = reason,
        request_path = path,
        sample_rate = sample_rate,
    }
end

local function log_stream(conf, ctx)
    local stream_conf = conf.stream
    if not stream_conf or stream_conf.enabled == false then
        return
    end

    local status = tonumber(ngx.var.status) or 0
    local rate = stream_rate(conf, status)

    if rate <= 0 then
        return
    end

    if rate < 1 and math.random() >= rate then
        return
    end

    ensure_timer(conf)
    append_event(conf, build_stream_event(conf, status, rate), true)
end

local function log(conf, ctx)
    local stream_ok, stream_err = pcall(log_stream, conf, ctx)
    if not stream_ok then
        core.log.warn("cardo-auth-logger stream failed: ", stream_err)
    end

    local status = tonumber(ngx.var.status) or 0
    local auth = ngx.ctx.cardo_auth
    local reason = auth and auth.reason
    local result = auth and auth.result
    local always = should_always(reason, status, conf.always_reasons)
    local sample_rate
    local window_count = 0
    local suppressed = 0

    if always then
        sample_rate = 1
    else
        local sample = conf.sample or {}
        local window_seconds = sample.window_seconds or 60
        gc_state(window_seconds)

        local key = (conf.gateway_id or "") .. "|"
            .. (ngx.var.route_id or "") .. "|"
            .. tostring(reason or (status >= 400 and "http_error" or "ok"))

        local window = state.windows[key]
        if not window or ngx.now() - window.start >= window_seconds then
            window = { start = ngx.now(), count = 0, emitted = 0 }
            state.windows[key] = window
            state.window_size = state.window_size + 1
        end

        window.count = window.count + 1
        window_count = window.count

        local first_n = sample.first_n or 3
        if window.count <= first_n then
            sample_rate = 1
        else
            sample_rate = result == "allow"
                and (sample.allow or 0.01)
                or reason_rate(conf, reason)
        end

        if sample_rate < 1 and math.random() >= sample_rate then
            inc_metric("suppressed", { conf.gateway_id or "", reason or "unknown" })
            return
        end

        if not allow_token(conf, (conf.gateway_id or "") .. "|" .. (ngx.var.route_id or "")) then
            inc_metric("suppressed", { conf.gateway_id or "", reason or "unknown" })
            return
        end

        suppressed = window.count - window.emitted - 1
        if suppressed < 0 then
            suppressed = 0
        end

        window.emitted = window.emitted + 1
    end

    ensure_timer(conf)
    append_event(conf, build_event(conf, ctx, sample_rate, window_count, suppressed), false)
end

function _M.log(conf, ctx)
    local ok, err = pcall(log, conf, ctx)
    if not ok then
        core.log.warn("cardo-auth-logger failed: ", err)
    end
end

function _M.check_schema(conf)
    return core.schema.check(schema, conf)
end

return {
    version = 0.2,
    priority = 1008,
    name = plugin_name,
    schema = schema,
    log = _M.log,
    check_schema = _M.check_schema,
}
