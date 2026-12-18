# 网关/服务器 Agent 镜像由仓库根目录作为构建上下文构建：
# docker build -f deploy/images/agent.Dockerfile .
FROM golang:1.25-alpine AS builder
WORKDIR /src/agent
COPY agent/go.mod agent/go.sum ./
RUN go mod download
COPY agent/ ./
RUN CGO_ENABLED=0 go build -ldflags "-s -w" -o /out/cardo-agent ./cmd/cardo-agent

FROM alpine:3.21

RUN apk add --no-cache ca-certificates docker-cli tzdata

COPY --from=builder /out/cardo-agent /usr/local/bin/cardo-agent
RUN chmod 0755 /usr/local/bin/cardo-agent && mkdir -p /var/lib/cardo-agent

# 控制面下发 sidecar 时通过环境变量注入 CARDO_AUTO_ENROLL=1 与入网参数。
ENTRYPOINT ["/usr/local/bin/cardo-agent"]
CMD ["run", "--data-dir", "/var/lib/cardo-agent"]
