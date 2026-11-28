# cardo-agent

网关代理：运行在 APISIX 主机上，主动连接 Cardo 控制面板，执行白名单的插件安装/回滚与四层监听命令。

## 构建

```powershell
pwsh tools/build-agent.ps1
# 或
$env:GOTOOLCHAIN='go1.25.5'; cd agent; go build -o bin/cardo-agent.exe ./cmd/cardo-agent
```

Linux：

```bash
cd agent
go build -o bin/cardo-agent ./cmd/cardo-agent
```

## 入网

在面板「插件包 → 网关代理」创建一次性 token，然后：

```powershell
cardo-agent enroll `
  --panel https://127.0.0.1:5443 `
  --token <token> `
  --name local-podman `
  --server-cert-sha256 <面板代理证书指纹> `
  --container cardo-apisix `
  --data-dir C:\ProgramData\Cardo\Agent
```

入网后会在数据目录写入 `agent.json`、`client.pem`、`client-key.pem`；证书 90 天，到期前自动续期。

## 运行

```powershell
cardo-agent run --data-dir C:\ProgramData\Cardo\Agent
```

代理只执行固定命令（`plugin.install/uninstall/rollback/verify/reload`、`stream.applyProfile/verify`、`status`），不提供任意 shell。配置修改前会备份 `config.yaml` 与受管插件文件，失败时恢复。

## 执行器

- `BundleInstaller`：面板生成，无代理时下载。
- `PodmanInstaller`：本阶段支持；通过 `podman cp/exec/restart` 写容器内插件目录与 `config.yaml`。
- Systemd/K8s：尚未实现；代理不会上报这些执行器。

## 注意

- APISIX 的 `plugins`/`stream_plugins` 是 **config.yaml 顶层键**；`extra_lua_path` 在 `apisix` 下。
- 插件变更使用 restart 以确保新 Lua 被加载；stream 监听使用 reload。
- 代理不持有 APISIX Admin/Viewer key。
