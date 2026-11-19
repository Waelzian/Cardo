# 示例应用

本目录的示例只使用公开 OIDC/OAuth 协议，不引用 `src/` 内部实现，用于验收和联调。

## 1. 前置条件

- 按《阶段2-验收.md》启动 PostgreSQL 与 IdP（`http://localhost:5080`）。
- 在控制台创建资源 `urn:mc609:resource:orders` 和 Scope `orders.read`。
- 准备三个客户端（也可以在控制台里按同样配置创建）：
  - `demo-web`：服务端 Web，回调 `http://localhost:5090/signin-oidc`，退出后跳转 `http://localhost:5090/signout-callback-oidc`。
  - `demo-spa`：浏览器 SPA，回调 `http://127.0.0.1:5174/callback`，退出后跳转 `http://127.0.0.1:5174/`。
  - `demo-device`：设备，Scope 包含 `openid profile email offline_access`。

## 2. SSR 示例（samples/web-client）

```powershell
$env:Oidc__ClientSecret = '<demo-web 的客户端密钥>'
dotnet run --project samples/web-client
```

打开 `http://localhost:5090`，点击“使用 MC609 登录”。示例使用 ASP.NET Core 官方 OIDC handler、授权码 + PKCE，登录后展示 access token、refresh token 和 userinfo。

## 3. SPA 示例（samples/spa-client）

```powershell
cd samples/spa-client
npm install
npm run dev
```

打开 `http://127.0.0.1:5174`。示例使用 `oidc-client-ts`，公开客户端 + PKCE；令牌保存在 sessionStorage；不使用 iframe 静默续期，刷新通过 `userManager.signinSilent()` 走 refresh token 完成（库会自动保存轮换后的新令牌）。

## 4. 设备流示例

```powershell
powershell -ExecutionPolicy Bypass -File samples/device-client.ps1
```

脚本会打印用户码和验证地址。在浏览器打开验证地址，登录后确认设备；脚本轮询 token 端点并输出令牌。

## 5. 上游 echo 示例（samples/upstream-echo）

阶段 4 网关验收用的最小上游，监听 `http://localhost:5091`。

```powershell
dotnet run --project samples/upstream-echo
```

- `GET /health`：健康检查。
- `ANY /echo`：回显方法、路径、查询、请求头、Cookie 名与请求体；`Authorization` 默认只说明是否存在与前缀。
- `GET /status/401`、`GET /status/403`：验证网关对上游状态码的原样透传。
- 本机验收需要确认内部 JWT 时，以 `Echo__RevealAuthorization=true` 启动；默认关闭，不用于共享环境。

## 6. 受保护 API 示例（samples/protected-api）

验证网关签发的内部 JWT。示例使用 ASP.NET Core JwtBearer，只依赖公开 OIDC 元数据与 JWKS，不引用 `src/` 内部实现。

```powershell
dotnet run --project samples/protected-api --urls http://localhost:5090
```

- `GET /health`：健康检查。
- `GET /api/me`：必须携带内部 JWT，回显 `sub`、`sid`、`azp`、`scope`、`email`、`groups` 等声明。
- `/echo`：匿名回显请求头与请求体，用于检查 `Authorization` 是否被网关剥离。

`appsettings.json` 默认 issuer `http://localhost:5080`、audience `urn:mc609:resource:orders`，按实际资源修改。完整契约见《[资源服务接入](../docs/资源服务接入.md)》。

## 7. 阶段 4 一条命令起演示环境

```powershell
powershell -ExecutionPolicy Bypass -File tools/phase4-demo.ps1
# 停止
powershell -ExecutionPolicy Bypass -File tools/phase4-demo.ps1 -Stop
```

脚本启动 PostgreSQL、Mailpit、平台 Host（`5080` + 网关 `5081`）、受保护 API（`5090`）与上游 echo（`5091`），日志在 `%TEMP%\mc609-phase4-demo\`。演示路由与取票命令见脚本输出和《[阶段4-验收](../docs/阶段4-验收.md)》。

## 8. 注意

- 客户端密钥通过环境变量或 user-secrets 注入，不提交到仓库。
- `demo-spa` 使用 `127.0.0.1`，不要与 `localhost` 混用；回调地址和 CORS origin 都按完整 origin 匹配。
- 阶段 2 不支持跨站 iframe silent renew；SPA 需要刷新时使用 refresh token。
- **refresh token 一次一换**：每次刷新都会返回新的 refresh token，旧的立即作废，客户端必须把新值持久化。只取 `access_token` 而丢弃新 `refresh_token`，下次刷新会重用旧值；超过 10 秒重用宽限后服务端会判定令牌泄漏并撤销整个令牌族，该会话的离线访问随即失效。直接使用 `oidc-client-ts` 的 `signinSilent()` 或按同样语义自行保存即可。
- 一个 access token 只面向一个资源；访问多个业务 API 时按资源分别发起授权。
