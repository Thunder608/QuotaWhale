# 🐋 QuotaWhale · 大肥鱼

<div align="center">

### 让 AI 用量，抬眼可见。

<img src="assets/badge-preview.png" alt="QuotaWhale 自用版鲸鱼图标与 Codex 额度图标并排显示" width="280">

<sub>自用版实际界面截图 · 不修改 Codex/ChatGPT 本体</sub>

**Windows 10/11 x64 · 原生轻量 · DeepSeek / 千问百炼**

</div>

正在写代码、跑任务，想知道 AI 还能用多少？不必切换到一堆控制台。QuotaWhale 将 API 余额和本机调用信息放在轻巧的窗口入口里，点击展开，点外部收起。

- **余额随手看**：DeepSeek 官方账户余额、千问/百炼现金余额和活动优惠券（依账户支持情况）。
- **跟随工作窗口**：自动对齐，切屏或缩放时暂时隐藏，避免遮挡。
- **有生命力的鲸鱼**：真实兼容调用事件会触发摆尾动画，供应商切换时图标随之变化。
- **轻巧易用**：Windows 原生组件，当前运行版 ZIP 约 91 KB，无需捆绑 Electron。
- **保护隐私**：凭据在本机加密保存，本机调用日志由你自行指定，不上传私密对话。

> **当前版本：1.2.0-rc.1（发布候选）**。已完成构建与合成测试、百炼账户查询验证；官方 DeepSeek 实际账户及第三方 Windows 电脑仍待实测。软件尚未代码签名。非 OpenAI、DeepSeek 或阿里云官方项目。

[查看候选版下载与更新记录](../../releases) · [反馈问题](../../issues)

---


## 为什么做它

每天在编程窗口里跑模型时，余额和本机使用量分在不同页面。QuotaWhale 采用一个可跟随窗口的迷你入口，左键展开后查看余额、使用记录和账户管理。切换供应商时图标随之变化。对话/项目记录只有在你明确选择的日志位置存在兼容事件时才展示；动画也由该事件触发，而不是猜测推理状态。

## 首版支持范围

| 数据源 | 支持的数据 | 连接方式 |
|---|---|---|
| DeepSeek 官方开放平台 | 接口返回各币种可用、充值、赠送余额 | 在本机账户管理录入你自己的官方 API Key |
| 千问 AI 平台 / 百炼按量付费 | 官方 CLI 返回的账号可用余额、现金、活动优惠券，以及已出账消费（数据可用时） | 单独安装并登录官方千问 CLI，账户管理选择其脚本/Node |
| 本机调用记录 | 已记录的项目、上一轮 token 和运行状态 | 自愿选定兼容 JSONL 事件目录；不默认扫描私人的 Codex 对话 |

货币、代金券、赠款、Token 和订阅 Credits 属于不同口径；不合并不同供应商、不同币种或未确认抵扣范围。非货币折扣不显示成现金。账户已出账数据和本机 token 不互相替代。暂无支持的订阅/厂商明确留空，不声称免费或余额为零。

目前仅支持上述两种余额数据源。内部采用供应商适配器，未来依据使用者反馈逐步接入其他服务，不预先声称全部兼容。

## 安装与启动

1. 下载 release ZIP 和对应 SHA256 文件，核对后完整解压。不要在 ZIP 压缩包内部直接运行。
2. 系统要求 Windows 10/11 x64、.NET Framework 4.x，推荐 4.8。DeepSeek 官方余额不需要 Python、Node 或 Electron；千问 CLI 模式另需要官方 CLI 和可用的 Node.js（具体版本看官方文档）。
3. 双击 Check.cmd 验证文件；双击 Install.cmd 安装到当前用户的本地程序目录（无需管理员权限），会注册**一个**仅当前用户的登录/解锁/恢复启动任务。
4. 打开 Codex/ChatGPT 桌面应用。点击入口 → 账户管理 → 选择数据源。首次启动未配置时不发起联网查询。
5. 若只是想试用而不安装，在解压后的 runtime 目录双击 QuotaWhale-Lifecycle.exe。它会在可识别的 Codex/ChatGPT 图形窗口出现时启动组件；要退出，不必结束原应用。正常安装后可从开始菜单 QuotaWhale 重新显示挂件。
6. 已知应用系统策略可能阻止来自互联网的未签名 PowerShell 脚本：仅在核对可信 SHA256 后使用 Windows 的文件属性解除下载包阻止再解压；不要关闭杀毒、不要修改系统执行策略。也可以先用便携 EXE。发布候选尚未代码签名。

## 连接余额

### DeepSeek 官方

在 https://platform.deepseek.com/ 创建你自己的 API Key 后，只粘贴到挂件本机账户设置，不在聊天/命令行/Issue 中发送。Key 仅在本机使用 DPAPI 当前用户加密保存，用于固定的官方 GET 余额接口：
https://api-docs.deepseek.com/zh-cn/api/get-user-balance/

该公开接口不提供账户每天的准确消费，因此不会把余额变化当成消费。无可用账户时显示未配置/未同步，真正的零才显示零。

### 千问 AI 平台

按照 [官方 CLI 文档](https://platform.qianwenai.com/docs/api-reference/preparation/cli) 安装并完成登录；例如官方包安装命令是：

    npm install -g @qianwenai/qianwen-cli
    qianwen auth login
    qianwen billing balance summary --format json

只在自己的终端运行，勿把登录令牌或实际 JSON 发到聊天或 GitHub。账户设置中选择安装好的官方 qianwen.js 文件，并在需要时选择 Node 可执行文件。Windows npm 全局模块目录可用 npm root -g 查询；默认官方 CLI 文件位于 @qianwenai/qianwen-cli/dist/bin/qianwen.js。不要选非官方脚本。程序只执行余额、活动优惠券和已出账按量消费的读取命令，不发起推理、充值、购买或修改账户操作。

不同站点/登录方式权限可能不同。只支持能由上述官方 CLI 查询到的账户，不使用模型 API Key 猜账单。CLI 是独立依赖，本项目不分发该 CLI、Node.js 或其凭据。CLI 自身可能有自己的诊断采集规则；详情见官方说明。

## 操作

- 默认仅在目标窗口前景显示，切屏时隐藏并恢复，使用当前供应商图标。放大缩小过程中暂隐藏，窗口稳定再对齐。
- 左键打开面板，点击其他位置或 Esc 收起；账户模式与位置选项在面板内。
- 本机使用/项目记录需提供兼容事件：见 LOCAL-LOGS.md。没有来源/日志时显示未接入或暂无记录，不会自动读取任意聊天。只有真实 running 事件激活动效。
- 退出组件不影响 ChatGPT/Codex 的任务。开始菜单 QuotaWhale 可以恢复显示。
- Uninstall.cmd 只卸载公开版已登记程序、自己的启动任务和快捷方式；保留本机数据、设置和回滚备份。如需彻底删除个人记录，先确认确实不再需要，再手动清理自己的安装目录。不会涉及原来用户的个人开发版目录。

## 安全、许可与状态

见 SECURITY.md 与 THIRD_PARTY_NOTICES.md。项目与 OpenAI、DeepSeek、阿里云无官方关联。品牌图标仅标识对应的实际接入供应商。

原创代码拟采用 MIT，需项目所有者决定并在首次公开之前明确批准，参考 LICENSE-PROPOSED.md。第三方素材按其上游告知保留来源及许可；不从任何其他同类项目复制实现。

本项目当前没有遥测、没有自动充值、没有自动修改 AI 客户端，也不会将本地聊天上传给第三方模型。界面中数值不作为财务结算依据；具体账单以服务商为准。

## English summary

An unofficial native Windows quota companion for Codex/ChatGPT. The first candidate supports the DeepSeek official balance API and the Qianwen/Bailian official CLI account balance and eligible coupons. It keeps official account data separate from optional locally produced usage events, switches provider indicators, and uses an incremental, non-intrusive window-follow overlay. No inference calls, account modifications or external telemetry are required by this application. Additional providers may be added through independent adapters based on user feedback.