# 八家公司为何催促后量子迁移？用 C# 实测一次登录里的安全升级

视频：（发布后补链接） · 本期 tag：[`2026-12-pqc-login-v1`](https://github.com/JerryLuo5799/video-demos/tree/2026-12-pqc-login-v1)

2026 年 12 月，多家科技公司联名支持尽快迁移到 NIST 后量子密码标准。这个目录跟着一次登录走，实测两项升级（外加一段 ML-KEM API 演示）：

1. **传输：混合密钥交换**。同一个 ASP.NET Core 登录应用放在两个 nginx TLS 终止点后面。旧终止点用 OpenSSL 3.0，新终止点用 OpenSSL 3.5，应用代码和 nginx 配置都相同。同一个客户端分别连接，看实际协商到的密钥交换组。
2. **ML-KEM 是什么**。用 .NET 10 的 `System.Security.Cryptography.MLKem` 做一次封装和解封装，打印公钥、密文、共享密钥的字节数。
3. **存储：密码哈希迁移（和量子无关）**。一个预置的老账号，密码按 ASP.NET Core Identity V3（PBKDF2）存储。用户第一次输对密码时，服务端用这次提交的密码生成 Argon2id 哈希，并按版本号条件写回。

## 结果

完整结果见 [`out/summary.md`](out/summary.md)（由脚本生成），原始输出在 [`out/runs/`](out/runs/)，视频里用的节选在 [`out/excerpts/`](out/excerpts/)。

| 检查 | 结果 |
|---|---|
| 旧终止点（nginx 1.28 / OpenSSL 3.0.17） | TLSv1.3，`Peer Temp Key: X25519` |
| 新终止点（nginx 1.30 / OpenSSL 3.5.9） | TLSv1.3，`Negotiated TLS1.3 group: X25519MLKEM768` |
| Edge 158（CDP `keyExchangeGroup`，可选脚本） | 旧 X25519，新 X25519MLKEM768 |
| 服务器握手签名（CertificateVerify，两边相同） | `ecdsa_secp256r1_sha256`：证书密钥是传统的 ECDSA P-256，签名没有迁移 |
| ServerHello（旧 → 新） | 122 → 1,210 字节 |
| ClientHello：只给 X25519 / 只给混合组 / OpenSSL 3.5 默认 | 310 / 1,486 / 1,544 字节 |
| ML-KEM-768：公钥 / 密文 / 共享密钥 | 1,184 / 1,088 / 32 字节，两端共享密钥相同 |
| 登录：输错 → 输对 → 退出 → 再输对 | 401 → 200 → (退出 200) → 200；`/me` 依次 401 / 200 / 401 / 200 |
| 账户记录 | pbkdf2/v1 → pbkdf2/v1 → argon2id/v2 → argon2id/v2 |
| 单元测试 | 8 个全部通过（包括 SQLite 条件更新、两个写入冲突场景、不降级更强的 Argon2id 参数） |

## 测量口径

- **协商组**：用 OpenSSL 3.5 `s_client` 的默认配置，每个终止点新建一次连接。结果是确定的，所以各跑一次。旧 OpenSSL 3.0 不支持混合组，所以输出里没有 `Negotiated TLS1.3 group` 这一行，只有 `Peer Temp Key: X25519`。
- **ClientHello 大小**：和协商组分开测。服务端、客户端、SNI 都不变，只用 `-groups` 改客户端提供的组。数字取 `-msg` 打印的第一个 ClientHello 握手消息的 `length`。默认配置会同时带 X25519MLKEM768 和 X25519 两个 key share，超过了常见的单个 TCP 段（以太网上 MSS 通常约 1,460 字节），可能要分成两个段发送；具体取决于路径上的 MSS，这里没有抓包测。这些数字只代表这两个镜像和这个客户端版本。
- **协商组**的连接都校验了 demo 证书和主机名（`Verification: OK`）。`s_client` 的原始输出含会话票据，只留在 `.work/`；`out/` 里只保存消息头和测量用的几行。
- **登录流程**：全部经过新终止点。每步之后用 `/me` 检查会话 cookie 是否有效。`/debug/account/{name}` 只返回算法和记录版本，不返回哈希，并且只在 `DEMO_MODE=1` 时开放。**它只用于演示**，真实系统不要开这样的接口。种子账号的密码由 `run.sh` 每次随机生成，不进 git。

## 设计要点

- `src/LoginApp/LoginService.cs`：
  1. 先按存储的格式验证密码；
  2. 输错就直接返回，不改记录；
  3. 旧格式验证通过后，用这次提交的密码和新的随机盐生成 Argon2id 哈希（OWASP 最低配置：19 MiB、2 次迭代、并行度 1）；
  4. 按读到的 `CredentialVersion` 条件更新，同一条 SQL 里把版本号加一；
  5. 更新了 0 行，说明记录在这期间被改过：按最新记录重新验证一次，通过才签发会话；
  6. 记录写好以后才签发会话。
- 老账号要等用户下一次登录时才能迁移，因为只有那时才拿得到明文密码。长期不登录的账号要另行处理，例如到期强制重置密码。
- “升级代理，应用不用改”只适用于 TLS 在代理这一层结束的部署。本 demo 里代理到应用这一跳是明文 HTTP；真实环境里，这一跳、内部服务之间的连接，以及应用直接对外的 HTTPS 都要盘点。
- 混合密钥交换保护的是会话密钥，防的是“先收集、后解密”。证书签名仍是传统算法，签名迁移（ML-DSA）另算。
- Argon2id 只在存储的参数低于策略时才重新哈希，不会把更强的参数降级；格式坏掉或参数超出上限的记录直接按登录失败处理。
- **这不是生产代码**：没有限流、防伪令牌（antiforgery），cookie 里也没有安全戳（security stamp），所以密码重置以后旧会话不会自动失效。端口只绑定在 127.0.0.1。

## 重跑

需要：Git Bash（Windows）或 bash、Docker、.NET SDK 10+、Python 3.11+，以及 PATH 上的 OpenSSL 3.5+ 命令行客户端（Git for Windows 自带）。不需要信任本地证书：所有请求都跳过证书校验，只看握手参数。

```bash
./run.sh        # 本机 publish → 生成自签证书 → 起容器 → 跑全部检查 → 写 out/ → 停容器
./run.sh down   # 只停容器
```

- 镜像全部按 digest 固定：`nginx:1.28-bookworm` 和 `nginx:1.30`（[`docker/compose.yaml`](docker/compose.yaml)）；`mcr.microsoft.com/dotnet/aspnet:10.0`（登录应用）；`mcr.microsoft.com/dotnet/runtime:10.0-azurelinux4.0`（ML-KEM，需要 OpenSSL 3.5）。
- SDK：`global.json` 要求 .NET 10（允许 10.0.x 的更新版本）。实跑用的是 10.0.404，客户端是 Git for Windows 自带的 OpenSSL 3.5.5。
- 证书私钥、SQLite 库、publish 输出都在 `.work/`，不进 git。
- 浏览器（可选，不在 `run.sh` 里）：[`scripts/edge_probe.py`](scripts/edge_probe.py) 用 Playwright 打开 Edge，通过 CDP 读浏览器报告的协商组。结果在 [`out/browser/edge-cdp.json`](out/browser/edge-cdp.json)：Edge 158 连旧终止点是 X25519，连新终止点是 X25519MLKEM768。

## 样本规模

每项检查跑一次：协商组和字节数由协议和版本决定，结果是确定的。登录流程按固定顺序跑一遍。重跑结果应当完全一致；只有 OpenSSL 或镜像版本变了，字节数才可能略有变化。

## 发布后改动

（暂无）
