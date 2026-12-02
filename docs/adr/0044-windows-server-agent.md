# Windows 服务器 Agent

> 状态：accepted（2026-12-02）。修订 [ADR-0019](0019-server-agent-go.md) 的平台范围：Linux + Windows，macOS 仍排除。

## 背景

Agent 代码已包含 Windows 路径规范化、SCM 服务枚举、ConPTY 与 gopsutil 采集，但 M3 原范围只承诺 Linux；Windows 侧存在服务名缺少校验、覆盖上传非原子、`Wait()` 不可取消、服务状态映射不一致、网络盘导致采集阻塞等缺陷。项目负责人要求把 Windows 纳入正式计划。

## 决定

1. **平台**：Linux 与 Windows 正式支持；macOS 排除。
2. **形态**：Windows Service，默认 LocalSystem，服务名 `CardoAgent`，数据目录 `C:\ProgramData\Cardo\Agent`；提供 `install/uninstall/status` 脚本。
3. **能力**：遥测、SCM 服务库存与启停、文件浏览/传输、ConPTY 终端与录制；**不支持容器**；命令白名单仅服务动作，不引入 PowerShell 任意脚本。
4. **安全**：强制文件根目录白名单；盘符/UNC/长路径/ADS/Junction/保留设备名校验；覆盖上传用 `MoveFileEx(MOVEFILE_REPLACE_EXISTING)`；服务名做字符白名单。
5. **性能**：空闲 RSS ≤60MB、CPU ≤1%；磁盘枚举 30s 并跳过断连网络盘。
6. **交付**：M3.0a 交付可用 Windows Agent；安装包为 zip + `install.ps1`，首版不做 MSI；自更新随 M3.1-F，helper 进程停服务→替换→启动→失败回滚。
7. **验收**：本机 Windows 宿主运行 Agent，连同一控制面；场景为服务启停、文件传输、ConPTY 终端与录制。

## 后果

- Agent 需处理两类服务管理与终端抽象，测试与文档成本上升。
- 文件路径与权限语义按平台分别定义；根目录白名单是硬性安全边界。
- 容器管理在 Windows 上明确不支持；需要时单列里程碑。
