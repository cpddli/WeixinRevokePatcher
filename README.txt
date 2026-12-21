微信防撤回补丁（撤回提示原位版） v1.2（适配微信 4.1.8.28）
============================================================

是什么
------
RevokeMsgPatcher v2.2 的微信 4.x「防撤回」只把 revokemsg 里的 newmsgid 弄坏（1 字节），
结果是：原消息留下了，但「xxx 撤回了一条消息」提示只能追加在会话最底部（不知道撤回的是哪条）。
本工具会先把旧补丁字节撤掉，再调用 BetterWX v2.2.0 的「防撤回」
（函数级补丁：原消息保留 + 提示紧跟被撤回的那条消息 + 「已阻止 」前缀）。

v1.1 在保留 BetterWX v2.2.0 对微信 4.2.1.11 适配的基础上，新增对微信 4.1.8.28 的支持。

v1.2 外壳安全更新：只允许识别到 4.1.8.28 / 4.2.1.11 的 DLL 进入写入流程；安装和还原前会保存 DLL、BetterWX 备份、旧补丁备份的事务快照；外部命令超时、退出状态无法确认或后置状态未确认时会停止并回滚；不再把所有失败自动改成 --force 重试。

文件
----
WeixinRevokePatcher.exe   本工具（WinForms 界面，需管理员权限）
betterwx.exe              BetterWX v2.2.0（已修改，支持微信 4.1.8.28 防撤回）
README.txt                本说明
src/                      修改后的源码（C# 外壳 + Rust BetterWX 补丁部分）
docs/适配微信4.1.8.28.md  4.1.8.28 适配说明与验证记录

两个 exe 必须放在同一个文件夹里。

用法
----
1. 把整个文件夹拷到目标电脑（U 盘 / 网盘都行）。
2. 先退出微信。
3. 双击 WeixinRevokePatcher.exe（会弹 UAC，点「是」）。
4. 程序会自动找微信目录：
   - 注册表 HKCU\Software\Tencent\Weixin 的 InstallPath
   - C:\Program Files\Tencent\Weixin、C:\Program Files (x86)\Tencent\Weixin、D:\Weixin
   找不到就点「…」，选 …\版本号目录\Weixin.dll。
5. 点「安装补丁」：
   - 如果同目录存在微信 4.1.8.28 官方原版备份 Weixin.dll.bak
     （SHA256 b5a1d6c278ce0dc35282f8f5e682eb121c6d400ea9e44a819d47210dab8396f1），
     而当前 Weixin.dll 已被其它补丁（如旧版 BetterWX-UI / RevokeMsgPatcher）改过，
     会先把 Weixin.dll 恢复成官方原版，再打新补丁；官方备份保持不动。
   - 否则如果检测到 RevokeMsgPatcher 旧补丁字节，会先自动撤销（原文件备份成 Weixin.dll.rmp.bak）；
   - 然后调用 betterwx.exe enable revoke 打上 BetterWX 防撤回；
   - 成功后重新打开微信，让别人撤回一条消息：原消息还在，提示就在它下面。
6. 「备份还原」：调用 betterwx.exe restore 回到打补丁前；如果存在 Weixin.dll.rmp.bak，
   会问你要不要一并恢复到原来的 RevokeMsgPatcher 旧补丁状态。

命令行（可选）
--------------
WeixinRevokePatcher.exe --cli status  [Weixin.dll 路径]
WeixinRevokePatcher.exe --cli install [Weixin.dll 路径]
WeixinRevokePatcher.exe --cli restore [Weixin.dll 路径]

也可以单独用 betterwx.exe：
  betterwx.exe status  "…\4.1.8.28\Weixin.dll"
  betterwx.exe enable revoke "…\4.1.8.28\Weixin.dll"
  betterwx.exe restore "…\4.1.8.28\Weixin.dll"

支持的微信版本
--------------
- 微信 4.1.8.28（本版重点适配，已验证防撤回补丁可安装、状态为「已启用」、可还原）
- 微信 4.2.1.11（沿用 BetterWX v2.2.0 原有逻辑；本机没有该版本，未在本轮重新实测）

注意
----
- 4.1.8.28 上本次只适配了 BetterWX 的「防撤回」。自动登录、保留登录信息、系统通知、
  多账号共存等其它功能仍依赖 4.2.1.11 的新版日志符号，在 4.1.8.28 上仍显示「不可用」。
- 4.1.8.28 没有新版 BetterWX 用来定位「图片组信息继承条件」的日志字符串，因此该分支的
  额外改写被跳过；界面排序仍会按 sortSeq + localId 把提示排在原消息之后。
- 4.1.8.28 的图片组消息访问函数签名与 4.2.1.11 不同，原版的图片组访问器替换被跳过，
  普通文本/表情等消息的排序补丁正常应用。
- 微信升级后补丁会失效：重新跑一次本工具即可（必要时先「备份还原」）。
- 安装/还原时微信必须退出（程序会提示，并可帮你关掉微信）。
- 打补丁前 BetterWX 会把当时的 Weixin.dll 备份成同目录的 Weixin.dll.bak。
- 只改 Weixin.dll，不动聊天记录和其它文件。
