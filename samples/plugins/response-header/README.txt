# response-header 示例插件

用于 Phase 4 本机验收的最小 APISIX 插件：在路由响应中增加 `X-Cardo-Demo` 头。

## 打包与签名

```powershell
dotnet run --project tools/Cardo.PluginPack -- keygen --private deploy/secrets/plugin-signing.key --public deploy/secrets/plugin-signing.pub
dotnet run --project tools/Cardo.PluginPack -- pack --dir samples/plugins/response-header --out samples/plugins/response-header-1.0.0.tar.gz
dotnet run --project tools/Cardo.PluginPack -- sign --in samples/plugins/response-header-1.0.0.tar.gz --out samples/plugins/response-header-1.0.0-signed.tar.gz --key (Get-Content deploy/secrets/plugin-signing.key) --key-id demo-2026
```

把 `plugin-signing.pub` 的内容作为公钥在控制面板「插件包 → 签名公钥」注册（或调用
`POST /api/gateway/plugin-signing-keys`，body 为 `{ keyId, name, publicKey }`）。

## 安装

1. 在部署上开启「插件安装」（MFA）。
2. 上传 `response-header-1.0.0-signed.tar.gz`，批准版本。
3. 在「安装」页选择该版本，安装到在线代理。
4. 在路由上配置 `response-header`，值为任意字符串，发布后请求应出现该响应头。

无代理时可下载「安装包」，按包内 README 手工复制文件与合并 `config-fragment.yaml`。
