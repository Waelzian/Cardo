# M0 基线：改名、单初始迁移、IdP 数据迁移与本地 APISIX 环境

> 状态：accepted（2026-11-21）。

M0 需要把旧 YARP 控制台彻底切换到 Cardo 基线，同时保留 IdP 核心数据。直接沿用旧阶段迁移会留下网关表、旧命名与不可达的发布逻辑，因此重建迁移基线。

## 决定

1. **命名**：`Mc609.IdP/Data/Platform/Shared` 改为 `Cardo.Identity/Data/Platform/Shared`；类型 `CardoDbContext`、`CardoDefaults` 等同步改名。旧 `Mc609.Host/Gateway/Management/Web` 不参与改名，已迁至 `D:\tmp\mc609-legacy-2026-11-21`。
2. **单初始迁移**：删除旧阶段迁移，生成 `InitialCardo`。它创建 `identity`、`oidc`、`platform` 三套表，以及空的 `control`、`gateway`、`server` schema。Dapper 独占的运行态表（sessions、authorization_requests/codes、access/refresh/device tokens）在同一迁移中以 SQL 建表，因为 EF 模型不映射它们。
3. **数据迁移**：旧库 `mc609` 只读；`tools/migrate` 用 `postgres_fdw` 把 IdP 核心数据复制到 `cardo`。用户、凭据、Passkey、组、角色、客户端、资源、Scope、同意、签名密钥、平台设置与审计事件保留；运行态与会话不复制，强制重新登录。资源标识符 `urn:mc609:resource:*` 改写为 `urn:cardo:resource:*`；`platform.audit_logs` 迁入 `platform.audit_events`。
4. **密钥重新保护**：Data Protection 的应用名从 `mc609` 改为 `cardo`，用途从 `mc609.*` 改为 `cardo.*`，旧密文无法由新运行时解开。`tools/Cardo.Migrate` 用旧密钥环解密签名私钥与 TOTP 密钥，再用新密钥环重新加密；旧用途字符串只存在于迁移工具中。
5. **本地环境**：`deploy/compose` 提供 PostgreSQL、Mailpit、etcd 3.5 与 APISIX 3.21；`tools/dev-up.ps1` 在缺少 compose provider 时用 `podman run` 完成同样拓扑。APISIX 使用传统角色 + etcd，Admin API 仅本地开发暴露，密钥 `cardo-dev-admin-key` 只用于本地。
6. **不建空壳**：IdentityEdge 在 M1 创建，ServerControl 与 Go 代理在 M3 创建，`web/` 在 M1 创建。M0 不提交只有接口没有行为的项目。

## 后果

- 迁移后所有浏览器会话与令牌失效，用户需要重新登录；这是前缀切换的直接结果。
- 迁移加密数据必须拿到旧 Host 的 Data Protection 密钥环；缺失时只能放弃签名密钥并重新轮换，TOTP 用户需重新绑定。
- 干净库在 M1 初始化向导交付前无法创建首个管理员；M0 的验收路径是迁移旧库。
- 本地 APISIX 与生产部署分离：面板不管理 etcd 生命周期，只通过 Admin API 操作数据面。
- `Cardo.slnx` 不包含已迁出的旧项目；Git 标签 `legacy-yarp-console` 保留完整旧代码供参考。
