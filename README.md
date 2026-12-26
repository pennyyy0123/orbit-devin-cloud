# Orbit · Devin Cloud

轻量的 Windows 桌面客户端，通过本机登录的 Devin CLI 直连云端。在一个窗口提交任务、续聊、查看云端会话，并在每轮发送前核对所选的 GPT 配置。

![Orbit 主窗口](对话首页.png)

## 构建与运行

1. 在 64 位 Windows 上安装并登录 Devin CLI，确认命令 `devin acp --help` 列出 `--cloud` 选项。
2. 在仓库根目录运行 `src\build.cmd`，脚本使用 Windows 的 .NET Framework 4.x C# 编译器生成 `Orbit.exe`。
3. 双击 `Orbit.exe` 打开主窗口，或运行 `Orbit.exe --quiet` 仅启动托盘。关掉窗口后任务仍可继续，从托盘菜单可完全退出。

## 使用范围

- 当前版本面向 Free with ChatGPT 活动账号。发送前核验套餐、关联状态、Linux 环境与 GPT-6.3 Astra 预览选项。可选标准或持续推理。预览结束、接口变更或验证失败时，程序会阻止发送。
- 活动金抵扣符合条件的云端机器用量。关联的 ChatGPT 套餐承担 GPT 推理用量。界面里的余额需要手动记录，实际用量以 [Devin 官网](https://app.devin.ai/settings/usage) 为准。
- 本机凭据由已有的 Devin CLI 登录提供。请勿提交凭据、聊天记录或本机数据文件。Orbit 用 Windows DPAPI 加密本机会话记录。消息和可选仓库名会发往云端。

更多界面操作、计费限制与存储位置见[使用说明](使用说明.md)。

