<!-- See CONTRIBUTING.md for contributor guidelines / 请在提交前先阅读 CONTRIBUTING.md -->

## Summary / 变更摘要

<!-- Provide a clear summary of what this pull request does and why. / 请简要说明本 PR 的改动内容与动机。 -->


## Related Issues / 关联 Issue

<!-- Link resolved issues using GitHub closing keywords, e.g.:
Fixes #123
Closes #456
-->


## Change Type / 变更类型

- [ ] 🐛 Bug fix / 缺陷修复
- [ ] ✨ New control / 新增控件
- [ ] 🖥️ Platform / Renderer (Win32 / Linux X11 / Skia / Genie Effect) / 平台与渲染后端
- [ ] ⚡ Performance / 性能优化
- [ ] 📚 Docs / Wiki / 文档与百科更新
- [ ] 💥 Breaking change / 破坏性变更

## Current vs. Expected Behavior / 当前行为与预期行为

<!-- If this PR fixes a bug or changes UI behavior, briefly compare before vs. after. / 如涉及缺陷修复或交互变更，请简述变更前后对比。 -->

- **Before / 变更前**:
- **After / 变更后**:

## Implementation Notes / 实现说明

<!-- Highlight key architectural decisions, edge cases, or areas reviewers should focus on. / 说明关键实现思路、边界处理或需要重点 Review 的部分。 -->


## Screenshots / 2x Retina 视觉对比（如涉及 UI 改动）

<!-- For visual or control changes, attach 2x Retina screenshots covering Light/Dark and Classic Sequoia / Liquid Glass.
Tip: Run `dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --screenshot out.png --page <page> --style glass --theme light`
-->


## Mandatory Quality & Compatibility Checklist / 强制质量与兼容性检查清单

- [ ] Strictly targets ONLY `net48;net8.0;net9.0;net10.0;net11.0` (no `netstandard2.0`; `<MacUITargetFrameworks>` untouched) / 严格仅面向 5 个目标框架，未添加 `netstandard2.0`
- [ ] Verified `.NET Framework 4.8` compatibility (uses `MathHelper.Clamp`, no `Range`/`Index`/`HashCode`/`DateOnly`/`TimeOnly`/`OperatingSystem.IsWindows()`/`string.Contains(..., StringComparison)`/`GetValueOrDefault`) / 已核验 `.NET Framework 4.8` API 兼容性
- [ ] Built cleanly with `dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true` (0 warnings, 0 errors) / 已通过零警告严格编译检查
- [ ] All xUnit v3 tests pass across all 5 TFMs (`dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build`) / 全部 5 个框架单元测试通过
- [ ] Supports Classic Sequoia & Liquid Glass + Light & Dark + `MacLocalization.Current` (for UI controls; no hardcoded English-only strings) / UI 控件完整适配双代际视觉风格、明暗主题与本地化
- [ ] Included 2x Retina screenshots (for visual/control changes) and updated docs / `CHANGELOG.md` if applicable / 已附带 2x Retina 截图并同步更新相关文档
