# Security Policy / 安全策略

## Supported Versions / 受支持的版本

Security fixes are actively provided for the following release lines of **MacUI.Sharp** (`MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, and `MacUI.Sharp.Linux`):

| Version / 版本 | Supported / 是否支持 |
| :--- | :---: |
| `1.0.x` (including `1.0.0-rc.1`) | ✅ Supported |
| `< 1.0.0` | ❌ Unsupported |

---

## Reporting a Vulnerability / 漏洞披露渠道

**Please do NOT report security vulnerabilities through public GitHub issues, pull requests, or discussions.**
**请勿通过公开的 GitHub Issue、PR 或讨论区披露安全漏洞。**

Instead, please report potential vulnerabilities privately using **GitHub Security Advisories**:

👉 **<https://github.com/xiaobai-Lethe/MacUI.Sharp/security/advisories/new>**

### What to Include in Your Report / 报告建议包含的信息

To help us triage and remediate the issue quickly, please include:

1. **Affected Package(s) & Version**: e.g. `MacUI.Sharp.Win32 1.0.0-rc.1`, `MacUI.Sharp.Linux`, `MacUI.Sharp.Skia`, or `MacUI.Sharp`.
2. **Target Framework & OS**: e.g. `net48` / `net8.0`–`net11.0`, Windows 10/11 or Linux X11 distribution.
3. **Vulnerability Details & Impact**: e.g. unsafe memory access or buffer over-read in P/Invoke interop (`Win32Native` / `X11Native`), clipboard/IME handling issues, native surface lifecycle use-after-free, or denial-of-service crashes.
4. **Minimal Reproduction Steps / Proof of Concept**: Clear code or steps to verify the issue.

### Response & Disclosure Timeline / 响应与修复流程

- **Acknowledgment**: Within **72 hours** of receiving a report.
- **Triage & Verification**: Within **7 days**, we will confirm the impact and target fix timeline.
- **Coordinated Release**: Once a patch is verified across all 5 TFMs (`net48;net8.0;net9.0;net10.0;net11.0`), we will publish a patched NuGet release and coordinate public disclosure via the GitHub Security Advisory with full credit to the reporter (unless anonymity is requested).

Thank you for helping keep MacUI.Sharp and its users safe!
