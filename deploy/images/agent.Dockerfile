FROM alpine:3.20

RUN apk add --no-cache ca-certificates

COPY cardo-agent-linux-amd64 /usr/local/bin/cardo-agent
RUN chmod 0755 /usr/local/bin/cardo-agent

# Node Agent 自身不暴露业务端口；入网与运行参数通过环境变量传入。
ENTRYPOINT ["/usr/local/bin/cardo-agent"]
