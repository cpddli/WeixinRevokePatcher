微信防撤回补丁（撤回提示原位版） v1.0
=====================================

是什么
------
RevokeMsgPatcher v2.2 的微信 4.x「防撤回」只把 revokemsg 里的 newmsgid 弄坏（1 字节），
结果是：原消息留下了，但「xxx 撤回了一条消息」提示只能追加在会话最底部（不知道撤回的是哪条）。
本工具会先把 RevokeMsgPatcher 的旧补丁字节撤掉，再调用 BetterWX v2.2.0 的「防撤回」
（函数级补丁：原消息保留 + 提示紧跟被撤回的那条消息 + 「已阻止 」前缀）。

文件
----
WeixinRevokePatcher.exe   本工具（WinForms 界面，需管理员权限）
betterwx.exe              BetterWX v2.2.0（github.com/zetaloop/BetterWX，Unlicense）
两个文件必须放在同一个文件夹里。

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
   - 如果这台电脑之前用 RevokeMsgPatcher 打过补丁，会先自动撤销它的字节（原文件备份成 Weixin.dll.rmp.bak）；
   - 然后调用 betterwx.exe enable revoke 打上 BetterWX 防撤回；
   - 成功后重新打开微信，让别人撤回一条消息：原消息还在，提示就在它下面。
6. 「备份还原」：调用 betterwx.exe restore 回到打补丁前；如果存在 Weixin.dll.rmp.bak，
   会问你要不要一并恢复到原来的 RevokeMsgPatcher 旧补丁状态。

命令行（可选）
--------------
WeixinRevokePatcher.exe --cli status  [Weixin.dll 路径]
WeixinRevokePatcher.exe --cli install [Weixin.dll 路径]
WeixinRevokePatcher.exe --cli restore [Weixin.dll 路径]

注意
----
- BetterWX v2.2.0 是针对微信 4.2.1.11 做的，其它版本不一定行（可以试）。
- 微信升级后补丁会失效：重新跑一次本工具即可（必要时先「备份还原」）。
- 安装/还原时微信必须退出（程序会提示，并可帮你关掉微信）。
- 打补丁前 BetterWX 会把当时的 Weixin.dll 备份成同目录的 Weixin.dll.bak。
- 只改 Weixin.dll，不动聊天记录和其它文件。
