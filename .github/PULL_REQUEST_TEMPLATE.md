<!-- See CONTRIBUTING.md for contributor guidelines / 提交前请先阅读 CONTRIBUTING.md -->

## Summary / 变更摘要

<!-- Provide a clear summary of what this pull request does and why. / 请简要说明本 PR 的改动内容与原因。 -->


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
- [ ] 📚 Docs / 文档更新
- [ ] 💥 Breaking change / 破坏性变更

## Current vs. Expected Behavior / 变更前后对比

<!-- If this PR fixes a bug or changes UI behavior, briefly compare before vs. after. / 如涉及缺陷修复或交互调整，请简述变更前后差异。 -->

- **Before / 变更前**:
- **After / 变更后**:

## Implementation Notes / 实现说明

<!-- Highlight key design choices, edge cases, or areas reviewers should focus on. / 说明关键实现思路、边界处理或需要重点 Review 的部分。 -->


## Screenshots / 界面截图（如涉及 UI 改动）

<!-- For visual or control changes, attach screenshots covering Light/Dark and Classic / Liquid Glass where relevant.
Tip: Run `dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --screenshot out.png --page <page> --style glass --theme light`
-->


## Checklist / 提交前检查

- [ ] 保持目标框架为 `net48;net8.0;net9.0;net10.0;net11.0`（未修改 `<MacUITargetFrameworks>`，未引入 `netstandard2.0`）/ Keeps target frameworks as `net48;net8.0;net9.0;net10.0;net11.0`
- [ ] 兼容 `.NET Framework 4.8`（使用 `MathHelper.Clamp` / `PlatformInfo`，未使用 `Range`/`Index`、`HashCode`、`DateOnly`、`TimeOnly`、`string.Contains(..., StringComparison)` 或 `GetValueOrDefault`）/ Verified `.NET Framework 4.8` API compatibility
- [ ] 编译零警告：`dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true` / Builds with zero warnings
- [ ] 单元测试全部通过：`dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build` / All xUnit v3 tests pass across supported frameworks
- [ ] 如涉及 UI 控件：已适配经典 Sequoia 与液态玻璃（Liquid Glass）风格、浅色/深色主题及 `MacLocalization.Current` 多语言（无硬编码英文文案）/ UI controls support Classic & Liquid Glass, Light/Dark themes, and `MacLocalization.Current`
- [ ] 如涉及视觉改动或公开 API 变更：已附上截图并视情况更新文档或 `CHANGELOG.md` / Attached screenshots and updated docs or `CHANGELOG.md` if applicable
