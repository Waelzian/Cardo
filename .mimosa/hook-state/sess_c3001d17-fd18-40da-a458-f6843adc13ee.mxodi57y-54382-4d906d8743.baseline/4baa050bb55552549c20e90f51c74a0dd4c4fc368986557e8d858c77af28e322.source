#!/usr/bin/env bash
# 数据面端口可连 + Admin 可读 cardo-auth-logger schema。
# APISIX 镜像没有 curl/wget，用 bash /dev/tcp 发原始 HTTP 请求。
# 用法：healthcheck-apisix.sh [data-plane-port] [admin-port]
set -euo pipefail

data_port="${1:-9080}"
admin_port="${2:-9180}"

check_tcp() {
  local port="$1"
  exec 3<>"/dev/tcp/127.0.0.1/${port}"
  exec 3<&-
  exec 3>&-
}

check_tcp "${data_port}"

key="${CARDO_ADMIN_KEY:-}"
if [ -z "${key}" ]; then
  echo "CARDO_ADMIN_KEY is not set" >&2
  exit 1
fi

exec 3<>"/dev/tcp/127.0.0.1/${admin_port}"
printf 'GET /apisix/admin/plugins/cardo-auth-logger HTTP/1.0\r\nHost: localhost\r\nX-API-KEY: %s\r\n\r\n' "${key}" >&3
status_line="$(head -n 1 <&3 || true)"
exec 3<&-
exec 3>&-

case "${status_line}" in
  *" 200 "*) exit 0 ;;
  *)
    echo "plugin probe failed: ${status_line:-no response}" >&2
    exit 1
    ;;
esac
