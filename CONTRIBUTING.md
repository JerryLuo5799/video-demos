# 目录和命名规范

1. **顶层目录**：`yyyy-mm-slug`，月份取首次发布的月份。slug 用小写英文，1–3 个词，用连字符连接，不超过 24 个字符。不加语言前缀和期号。同月撞名时加一个区分词，不用 `-2`。发布后不改名。
2. **每集结构**：
   - 必须有：`README.md`（视频链接、环境版本、重跑命令、样本规模、tag）、`run.sh`（唯一入口，需要 Git Bash）、`out/`（视频里出现的真实输出）。
   - 按需建：`starter/`（被测对象的完整起始项目）、`src/`、`tests/`、`scripts/`（Python 用 snake_case，依赖写在 requirements.txt）、`task/`（给被测 agent 看的输入）、`acceptance/`（对 agent 隐藏的规则、测试、参考实现）、`.work/`（不进 git）。
3. **.NET**：每集自带解决方案和 `global.json`，根目录不放共享的构建配置。项目名用 PascalCase 短名，命名空间和项目名一致。
4. **输出**：
   - 多次实跑放 `out/runs/<条件>-<两位序号>/`，条件用英文词，例如 `direct-03`。
   - 汇总写 `out/summary.md` + `summary.csv`，节选放 `out/excerpts/`。
   - 这三样都由脚本生成，不手改。
5. **根目录**：只放本 README 索引、LICENSE、CONTRIBUTING.md、.gitignore、.editorconfig。
6. **引用**：
   - 视频发布时打 tag `<目录名>-v1`，视频简介链接这个 tag。
   - 之后的修复写进该集 README 的"发布后改动"。重跑数据就打 `-v2`，并写明和视频的差异。
7. **不要做**：
   - 跨集共享代码。
   - 提交第三方仓库（真需要时用 setup 脚本克隆固定的 commit）。
   - 提交未脱敏的会话记录（本机路径、用户名、密钥）。
