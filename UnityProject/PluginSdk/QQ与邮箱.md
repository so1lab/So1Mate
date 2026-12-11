# QQ 机器人与邮箱未读查询

适用于守一桌伴 0.7.2。QQ 连接器接收 QQ 开放平台机器人事件，登记事件类型和数量，支持桌面提醒。邮箱连接器应桌宠请求，通过加密 IMAP 查询收件箱未读数。桌宠管理页可查看调用结果。

## 在管理页绑定真实账号

1. 打开「管理 → 扩展 → 浏览示例」，在相应卡片点击「绑定账号」。首次使用时先确认安装。已经安装 1.0.0 的话，确认更新到 1.1.0。
2. **邮箱未读查询。** 输入完整邮箱地址、IMAP 服务器、TLS 端口和应用授权码，再点「验证并绑定」。QQ 邮箱默认使用 `imap.qq.com:993`，授权码需在网页邮箱设置中开启 IMAP 后生成。连接状态显示实际返回的未读数量，其他支持应用授权码登录的 IMAP 服务也可填写自己的服务器。[腾讯云邮箱接入说明](https://cloud.tencent.com/document/product/1270/55456)
3. **QQ 机器人。** 输入 QQ 开放平台的 AppID 和 AppSecret，再点「验证并绑定」。凭据验证通过后会显示本机回调地址。将你管理的公网 HTTPS 代理转发到该地址，代理需保留请求体和 QQ 签名相关请求头。把代理的公网 URL 填入 QQ 机器人后台并订阅机器人可用的消息事件。绑定窗口会分别显示凭据验证、本机监听、收到回调验证请求和收到签名消息的进度。[QQ 鉴权文档](https://bot.q.qq.com/wiki/develop/api-v2/dev-prepare/interface-framework/api-use.html) · [事件订阅与通知](https://bot.q.qq.com/wiki/develop/api-v2/dev-prepare/interface-framework/event-emit.html)
4. 绑定成功会启用对应扩展。到「能力与授权」逐项授权，点击「调用测试」，即可查询 QQ 机器人的近期通知或邮箱未读数。接入对话模型后，也可以和大肥鱼说「检查邮箱未读」，再确认调用。

使用 Windows 构建时无需单独安装 Python。账号、密钥和本机配对信息保存在当前 Windows 用户的凭据管理器。关闭绑定窗口后连接器随桌宠运行，重新启动桌宠会恢复连接器。在「已安装」可停用扩展，或者进入「管理账号绑定」删除凭据及撤销授权。当前 QQ 入口绑定的是官方机器人。

## 从命令行离线试用

下面的开发者示例需要 Python 3.9 或更新版本，并且使用单独导出的配对文件。已经通过管理页绑定账号的扩展须先解除绑定，才可导出独立配对文件。

1. 在「管理 → 扩展 → 浏览示例」安装并启用两个扩展。如需看 QQ 桌面提醒，在「已安装」开启 QQ 机器人的「自动回应」并保存。
2. 在「开发者」依次选择两个扩展并导出配对文件，建议保存到仅自己可访问的位置。
3. 点击「打开示例目录」，在此目录分别打开 PowerShell。将示例路径换成配对文件的实际路径，保持连接器窗口运行。

```powershell
python .\qq_client.py "C:\path\to\mori.qq.pairing.json" --simulate
python .\mail_client.py "C:\path\to\mori.mail.pairing.json" --simulate-unread 4
```

4. QQ 示例一启动就发布一条标为测试的通知。可以在桌面看到气泡，也可以在扩展执行记录里查看。到「能力与授权」分别选中「查看 QQ 机器人近期通知」和「检查邮箱未读」，授权后点击「调用测试」。模拟邮箱会返回 4 封未读。已接入对话模型时，也可以对大肥鱼说「检查邮箱未读」，再确认它提出的调用。

## 从命令行连接真实 QQ 机器人

1. 在 QQ 开放平台创建机器人，取得 AppID 和 Bot Secret。可用的私聊、群聊或频道事件由机器人后台已开通的权限决定。[QQ 机器人事件文档](https://bot.q.qq.com/wiki/develop/api-v2/dev-prepare/interface-framework/event-emit.html)
2. 在示例目录安装签名库，启动连接器。在提示符中输入 Bot Secret。给每个机器人使用独立且随机的 `--route-id`，下面的字符串是占位符。省略该参数时，连接器会生成随机路径并打印到当前终端。

```powershell
python -m pip install cryptography
python .\qq_client.py "C:\path\to\mori.qq.pairing.json" --app-id 12345678 --route-id "replace-with-your-random-route-id"
```

3. 用自己管理的 HTTPS 代理将唯一的回调路径转发到终端显示的本机地址。代理应保留原始请求体以及 `X-Bot-Appid`、`X-Signature-Timestamp` 和 `X-Signature-Ed25519` 请求头，只转发该路径，并限制请求频率和请求体大小。将代理的公网 HTTPS URL 填入 QQ 后台并勾选所需的消息事件。[QQ 签名校验](https://github.com/tencent-connect/bot-docs/blob/main/docs/develop/api-v2/dev-prepare/interface-framework/sign.md)
4. 在 QQ 沙箱中向机器人发一条测试消息，或在已授权的群聊、频道里 @ 机器人。连接器收到签名有效的事件后，桌宠扩展记录会出现 `plugin.mori.qq.message.received`。连接器终端显示回调已启动时，仍需等待 QQ 平台验证或推送通知。

近期通知数使用连接器本次运行中最近 30 分钟的数据，最多保留 512 个事件。个人 QQ 登录、聊天记录读取和消息发送不在此示例的范围内。此版本没有随附公网代理。

## 从命令行连接真实邮箱

邮箱须提供 TLS IMAP 和应用授权码登录。QQ 邮箱须先开通 IMAP 服务并生成授权码，默认服务器为 `imap.qq.com:993`。在提示符中输入授权码。其他提供相同登录方式的邮箱可通过 `--host` 和 `--port` 指定自己的服务器。仅支持 OAuth 的配置需要另行实现。[腾讯云 Email 连接器](https://cloud.tencent.com/document/product/1270/55456)

```powershell
python .\mail_client.py "C:\path\to\mori.mail.pairing.json" --user "your-address@qq.com"
```

然后在「能力与授权」点击「调用测试」。连接器收到授权任务才登录邮箱，查询 `STATUS INBOX (UNSEEN)`，返回未读数并退出该次邮箱会话。桌宠只收到数量或简短的错误信息，邮箱内容和授权码留在邮箱服务和本机连接器之间。[IMAP STATUS 命令](https://www.rfc-editor.org/rfc/rfc9051.html#name-status-command)

两个示例的账号密钥默认从终端隐藏输入，也可由部署环境分别注入 `MORIPET_QQ_BOT_SECRET`、`MORIPET_IMAP_APP_PASSWORD`。配对文件用于连接本机桌宠，到「开发者」可撤销配对。停止连接器可按 `Ctrl+C`。
