# WeixinRevokePatcher（微信防撤回补丁 · 撤回提示原位版）

> 让微信 4.x 的「防撤回」提示显示在**真正被撤回的那条消息下面**，而不是会话最底部。

RevokeMsgPatcher v2.2 的微信 4.x「防撤回」只改 1 个字节（把 revokemsg 里的 `newmsgid` 弄坏），
结果原消息是留下了，但 `"xxx" 撤回了一条消息` 提示只能作为一条新消息追加到会话末尾——看不出撤回的是哪条。

本工具做两件事：

1. 撤销 RevokeMsgPatcher 留在 `Weixin.dll` 里的旧补丁字节（防撤回 / 多开）；
2. 调用 [BetterWX](https://github.com/zetaloop/BetterWX) v2.2.0 的「防撤回」函数级补丁
   —— 原消息保留 + 提示紧跟被撤回消息 + `已阻止 ` 前缀。

## 下载 / 使用

到 [Releases](../../releases) 下载 `WeixinRevokePatcher_v1.0.zip`，解压后：

| 文件 | 说明 |
| --- | --- |
| `WeixinRevokePatcher.exe` | 本工具（WinForms 界面，需管理员权限） |
| `betterwx.exe` | BetterWX v2.2.0（github.com/zetaloop/BetterWX，Unlicense） |
| `README.txt` | 用法说明 |

1. 退出微信。
2. 双击 `WeixinRevokePatcher.exe`（UAC 点「是」）。
3. 程序会自动找微信目录；找不到就点「…」选 `…\版本号目录\Weixin.dll`。
4. 点「安装补丁」→ 重新打开微信 → 让别人撤回一条消息试试。
5. 「备份还原」可回到打补丁前（如果存在 `Weixin.dll.rmp.bak`，会问你要不要恢复原来的 RevokeMsgPatcher 状态）。

命令行：`WeixinRevokePatcher.exe --cli status|install|restore [Weixin.dll 路径]`

## 注意

- BetterWX v2.2.0 是针对 **微信 4.2.1.11** 做的，其它版本不一定行（可以试）。
- 微信升级后补丁会失效，重跑本工具即可（必要时先「备份还原」）。
- 只改 `Weixin.dll`，不动聊天记录和其它文件；BetterWX 会把打补丁前的文件备份成 `Weixin.dll.bak`。
- 提示文案会变成 `已阻止 "xxx" 撤回了一条消息 已阻止…`（BetterWX 前缀 + 服务端 content 自带后缀，略重复）。

## 目录

```
dist/     成品（exe + betterwx.exe + README.txt）
src/      WeixinRevokePatcher 的 C# 源码（Program.cs / app.manifest / build.ps1，用 .NET Framework 的 csc 编译）
docs/     原理分析与实测记录（分析报告.md）
```

## 原理（一句话）

RevokeMsgPatcher 的防撤回是 `Weixin.dll` 里 revokemsg sysmsg 解析函数（4.2.1.11 RVA `0x22C8AE0`）的一条 1 字节特征
（`mov [rsi+0x248], rax` → `sub …`），把 `newmsgid` 弄坏 → 找不到原消息 → 提示只能追加到末尾。
要「提示回原位」必须上函数级/代码洞级补丁（跳过 DeleteMessages、修 sortSeq、改视图排序等），即 BetterWX 的做法。
详见 [docs/分析报告.md](docs/分析报告.md)。

## 许可

- 本仓库的 `WeixinRevokePatcher` 代码：MIT。
- `dist/betterwx.exe` 来自 [zetaloop/BetterWX](https://github.com/zetaloop/BetterWX)（Unlicense）。
- 仅供学习交流，请遵守当地法律法规与软件许可协议。
