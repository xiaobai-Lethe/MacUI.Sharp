# Security Policy / 安全说明

## 支持版本

当前为 **MacUI.Sharp** 以下版本提供安全修复（涵盖 `MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32` 与 `MacUI.Sharp.Linux`）：

| 版本 | 是否维护 |
| :--- | :---: |
| `V0.1-RC`（包版本 `0.1.0-rc.1`）及后续 `0.1.x` | ✅ 支持 |

---

## 漏洞反馈方式

**请不要在公开的 Issue、PR 或讨论区中直接披露安全漏洞。**  
**Please do not report security vulnerabilities in public GitHub issues or pull requests.**

如发现可能的安全隐患（例如 Win32/X11 原生互操作内存越界、剪贴板/输入法处理异常或渲染资源生命周期问题），请通过 GitHub Security Advisories 私密提交：

👉 **<https://github.com/xiaobai-Lethe/MacUI.Sharp/security/advisories/new>**

提交时请尽量附带：

1. 受影响的包名和版本（例如 `MacUI.Sharp.Win32 0.1.0-rc.1` / `V0.1-RC`）；
2. 运行环境（操作系统及 .NET 版本）；
3. 简短的复现步骤或最小示例代码。

我们会在收到反馈后尽快确认并发布修复版本，感谢你一起维护社区安全！
