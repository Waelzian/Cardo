# etcd-auth 一次性初始化容器：官方 etcd 镜像不含 /bin/sh，无法串联 user add 与 auth enable。
# 从官方镜像取出静态 etcdctl，放进带 shell 的 alpine，保持版本与 etcd 服务一致。
FROM quay.io/coreos/etcd:v3.5.36 AS etcd

FROM docker.io/library/alpine:3.20

COPY --from=etcd /usr/local/bin/etcdctl /usr/local/bin/etcdctl

ENTRYPOINT ["/bin/sh", "-c"]
