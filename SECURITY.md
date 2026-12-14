# Security Policy / 安全说明

## 支持版本

当前为 **MacUI.Sharp** 以下版本提供安全修复（涵盖全部 6 个官方 NuGet 包：`MacUI.Sharp.Desktop`、`MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux` 与 `MacUI.Sharp.Templates`）：

| 版本 | 是否维护 |
| :--- | :---: |
| `V0.5-RC4`（包版本 `0.5.0-rc.4`）及后续 `0.5.x` | ✅ 支持 |
| `< 0.5.0-rc.4`（历史 `V0.1`–`V0.5-RC3` 预发布版） | ❌ 请升级至最新 `V0.5` |

---

## 漏洞反馈方式

**请不要在公开的 Issue、PR 或讨论区中直接披露安全漏洞。**  
**Please do not report security vulnerabilities in public GitHub issues or pull requests.**

如发现可能的安全隐患（例如 Win32 / Linux（X11 / 原生 Wayland）原生互操作内存越界、剪贴板/输入法处理异常或渲染API 资源生命周期问题），请通过 GitHub Security Advisories 私密提交：

👉 **<https://github.com/xiaobai-Lethe/MacUI.Sharp/security/advisories/new>**

提交时请尽量附带：

1. 受影响的包名和版本（例如 `MacUI.Sharp.Desktop 0.5.0-rc.4` / `MacUI.Sharp.Win32 0.5.0-rc.4` / `V0.5-RC4`）；
2. 运行环境（操作系统、显示协议及 .NET 版本）；
3. 简短的复现步骤或最小示例代码。

我们会在收到反馈后尽快确认并发布修复版本，感谢你一起维护社区安全！
