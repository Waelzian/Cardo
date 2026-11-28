local core = require("apisix.core")

local plugin_name = "response-header"

local schema = {
    type = "object",
    properties = {
        value = { type = "string", minLength = 1, maxLength = 200 },
    },
    required = { "value" },
}

local _M = {
    version = 0.1,
    priority = 1000,
    name = plugin_name,
    schema = schema,
}

function _M.check_schema(conf)
    return core.schema.check(schema, conf)
end

function _M.header_filter(conf, ctx)
    core.response.set_header("X-Cardo-Demo", conf.value)
end

return _M
