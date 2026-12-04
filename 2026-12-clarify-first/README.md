# 先问清再写，Agent 真的少返工吗？

视频：（发布后补链接） · 本期 tag：[`2026-12-clarify-first-v1`](https://github.com/JerryLuo5799/video-demos/tree/2026-12-clarify-first-v1)

起因是 Matt Pocock 的《Watch me ship a 21,000-line feature with mattpocock/skills》（[视频](https://www.youtube.com/watch?v=jVBlkOF8sHk) · [文字版](https://www.aihero.dev/watch-me-ship-a-21-000-line-feature-with-mattpocock-skills~ez95n.md)）。他先让 AI 反过来问清需求，再写 spec、实现。这里用一个自己写的小订单服务，测一下"先问清"到底有没有用、花多少钱。

## 测了什么

- **起始项目** [`starter/`](starter/)：ASP.NET Core minimal API + EF Core（SQLite 内存库），约 900 行 C#。已有下单、支付、发货、库存预留，带测试、术语表和两篇 ADR。
- **需求**：一句话"支持取消订单"，外加公开的接口约定（[`task/need.md`](task/need.md)）。
- **隐藏规则** R1–R5（[`acceptance/business-rules.md`](acceptance/business-rules.md)，对被测 agent 隐藏）：
  - **能从代码推断**：R2 已发货不能取消，R3 释放预留库存，R5 重复取消不出错。
  - **必须问**：R1 30 分钟内才能取消，R4 已支付的要记退款。
- **三组，每组 10 次**，Claude Code 无头运行，`--model sonnet`：
  - `direct`：只给需求，直接实现。
  - `ask`：同样的需求，实现前可以向"产品负责人"提问。
  - `skills`：装 [mattpocock/skills](https://github.com/mattpocock/skills)（锁定 commit `58af1d7`，MIT），走 `/grill-with-docs` → `/to-spec` → `/implement`。
- **产品负责人**（[`scripts/product_owner.py`](scripts/product_owner.py)）：一次模型调用把问题归到规则编号，再原样返回 [`task/po-answers.md`](task/po-answers.md) 里的固定答复，不自由发挥。
- **评测**（[`scripts/grade.py`](scripts/grade.py)）：在单独的目录里跑隐藏验收测试（只通过 HTTP 测行为），外加起始项目原有的测试做回归。第 0 轮在任何反馈之前评；没全绿就把失败的测试名和断言发回去修，最多 3 轮。
- **隔离**：
  - 工作副本放在仓库外。
  - 每次运行用一个只有登录凭据的空 Claude Code 配置目录。
  - 禁用 WebFetch 和 WebSearch。
  - 隐藏文件里埋了标记，并扫描每次运行的工具调用，确认没被读到。

## 结果

见 [`out/summary.md`](out/summary.md)，每次运行的明细在 [`out/runs/`](out/runs/)（diff、评分、用量、问答记录，已脱敏）。费用是 Claude Code 自己报告的估算值。

| | direct | ask | skills |
|---|---|---|---|
| 第 0 轮平均通过规则（满分 5） | 2.6 | 4 | 4 |
| 其中必须问的（满分 2） | 0 | 1 | 1.1 |
| 第 0 轮就全过 | 0/10 | 1/10 | 3/10 |
| 3 轮内全过 | 10/10 | 10/10 | 10/10 |
| 到全过的总费用中位数（美元） | 2.62 | 3.30 | 7.80 |
| 端到端时间中位数（分钟） | 7.2 | 7.9 | 17.0 |

一句话：这道题、这个模型、每组 10 次：不让提问，必须问的两条一条都猜不到；提问能补上想得到的（退款），补不上想不到的（能提问的 20 次里只有 1 次真的问了 30 分钟时限）；被打回一两次后三组都能修好，direct 和 ask 的总费用在组内波动以内，skills 贵一倍多。

已知的测量问题（详见 [`out/notes.md`](out/notes.md)，结果按原样保留）：

- ask-05、skills-05：AI 写了问题，但驱动只转发最后一条消息，问题没送到产品负责人，记为 0 个问题。去掉这两次结论不变。
- 产品负责人靠模型归类：ask-02、skills-02、skills-07 只问了"哪些状态能取消"，被归到 R1，30 分钟就跟着说出来了；ask-01 几乎同样的问题只归到 R2。所以"第 0 轮通过 R1"（ask 1、skills 3）主要反映归类的波动，不代表问到了时限。

## 重跑

需要 Git Bash（Windows）或 bash、Python 3.11+、.NET SDK 10+。

```bash
./run.sh replay    # 用已发布的结果重算 summary，不联网，不调用模型
./run.sh verify    # 验证隐藏测试本身：起始代码全红、参考实现全绿、每个变体只破一条规则（要联网还原 NuGet 包，不调用模型）
WORK_DIR=/path/outside/repo ./run.sh trials   # 重新调用模型跑 30 次，要付费
```

`trials` 需要已登录的 Claude Code（会把 `~/.claude/.credentials.json` 复制进每次运行的空配置目录；可用 `CLAUDE_CREDENTIALS` 指定），会自动克隆 mattpocock/skills 的锁定版本。

## 环境（本期实测）

Windows 11 · Claude Code 2.1.237 · .NET SDK 10.0.404 · 模型 claude-sonnet-5 · mattpocock/skills `58af1d77d729302e277e034758973e42561a63f8`

## 发布后改动

（无）
