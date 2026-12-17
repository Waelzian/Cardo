FROM golang:1.25-alpine AS builder
WORKDIR /src/observer
COPY observer/go.mod ./
COPY observer/ ./
RUN CGO_ENABLED=0 go build -ldflags "-s -w" -o /out/observe-gateway ./cmd/observe-gateway && \
    CGO_ENABLED=0 go build -ldflags "-s -w" -o /out/sample-gen ./cmd/sample-gen

FROM alpine:3.21
RUN apk add --no-cache ca-certificates tzdata wget && \
    addgroup -S observer && adduser -S -G observer observer
COPY --from=builder /out/observe-gateway /usr/local/bin/observe-gateway
COPY --from=builder /out/sample-gen /usr/local/bin/sample-gen

USER observer
EXPOSE 4318
ENTRYPOINT ["/usr/local/bin/observe-gateway"]
