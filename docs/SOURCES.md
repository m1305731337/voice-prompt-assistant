# 官方资料与查证边界

查阅日期：2026-11-28。文档和仓库会变化，进入实现时应记录实际采用的版本与提交号。

## 首版采用的组件

- 引擎使用 sherpa-onnx v2.0.3 Windows x64 no-tts CPU 预编译包。源码中的准备流程固定下载地址和 SHA-256，仅提取运行离线识别需要的文件。[官方发布](https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.3)
- 模型采用 SenseVoice Small INT8 ONNX，模型和词表固定至修订 `2365baeacb507f821a0c8120fcee3d484dba7a07`。[实际模型文件](https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/tree/2365baeacb507f821a0c8120fcee3d484dba7a07)
- 文本整理使用 OpenAI Responses API，可调整模型。实际请求指定 `store=false`。[接口说明](https://developers.openai.com/api/reference/resources/responses/methods/create) · [默认模型](https://developers.openai.com/api/docs/models/gpt-5.4-mini)

## Codex 项目与会话交接

- [Projects and chats](https://learn.chatgpt.com/docs/projects.md)：桌面项目可连接本地文件夹；从 New chat 可打开已有 ChatGPT 聊天并添加到 Codex 聊天。CLI 将工作目录作为项目，持久约定可写在 AGENTS.md。对话同步不等于把整个本地文件夹同步到另一台电脑。
- [ChatGPT Work and Codex](https://help.openai.com/en/articles/20001275-chatgpt-work-and-codex)：Codex 是桌面应用中的独立视图，历史与 ChatGPT 历史分开。

以上说明官方入口的存在，不证明当前助手已创建桌面 Codex 会话，也不保证每个账号、版本和界面的按钮完全相同。

## Handy：优先评估候选

- [源代码与 README](https://github.com/cjpais/Handy)
- [录音与快捷键设置](https://handy.computer/docs/general)
- [后处理](https://handy.computer/docs/post-processing)
- [粘贴方式](https://handy.computer/docs/paste-methods)
- [语音模型](https://handy.computer/docs/models)
- [SenseVoice Small 模型文件清单](https://huggingface.co/handy-computer/SenseVoiceSmall-gguf/tree/main)。Q8_0 约 253 MB，Q4_K_M 约 146 MB。此处按单个模型文件计，不含应用安装包。
- [常见问题](https://handy.computer/docs/faq)
- [LICENSE](https://github.com/cjpais/Handy/blob/main/LICENSE)

查阅资料显示：有快捷键听写与可配置后处理，可使用模型提供商 API 和自定义提示词；后处理是需要专门配置的功能。README 另列品牌使用限制，MIT 代码许可不等于可以沿用名称、logo 和图标。

尚未验证：本项目所需中文转写效果、具体发布版本的设置存储、录音取消与错误恢复、Windows 输入目标检查，以及本项目的定制与打包改动量。

2026-11-28 只读核对 Handy 提交 `e95d488805ed95268f5f0e7482b806c4d9851d51`。该版本整理失败会保留原文，并继续进入粘贴流程。其 Windows 粘贴函数检查当前前台窗口权限。项目早期评估曾比较录音与粘贴的窗口，期间也试用过就绪后额外按键的流程。当前以结束录音时的窗口为目标，处理完成后自动填入。[整理结果处理](https://github.com/cjpais/Handy/blob/e95d488805ed95268f5f0e7482b806c4d9851d51/src-tauri/src/actions.rs#L451-L512) · [粘贴调用](https://github.com/cjpais/Handy/blob/e95d488805ed95268f5f0e7482b806c4d9851d51/src-tauri/src/actions.rs#L893-L936) · [Windows 前台权限检查](https://github.com/cjpais/Handy/blob/e95d488805ed95268f5f0e7482b806c4d9851d51/src-tauri/src/clipboard.rs#L900-L918)

## OpenWhispr：对照候选

- [源代码](https://github.com/OpenWhispr/openwhispr)
- [Voice Agent](https://docs.openwhispr.com/help/agent/voice-agent)
- [普通听写的文本清理](https://docs.openwhispr.com/help/dictation/cleanup)。可独立配置自己的 OpenAI key，主要去口头语、补标点，适合作为忠实度对照。整理失败默认粘贴原文。Voice Agent 默认直接生成口述要求的交付物。
- [Windows 平台](https://docs.openwhispr.com/platform/windows)
- [按住或点击](https://docs.openwhispr.com/help/dictation/hold-or-tap)
- [本地模型](https://docs.openwhispr.com/guides/local-models)
- [免费与自带 API](https://docs.openwhispr.com/help/account/is-openwhispr-free)
- [LICENSE](https://github.com/OpenWhispr/openwhispr/blob/main/LICENSE)

查阅资料显示：有 Windows、BYOK 和可定制语音代理等能力。普通听写的清理与 Voice Agent 应区分；文档中的按住模式不应直接推断为 Voice Agent 同样支持。

尚未验证：是否能以可接受的改动量限定为“生成提示词而不执行任务”，以及具体版本的录音方式、取消、失败恢复、输入行为和中文效果。

## 费用和 API 配置

具体模型、接口、价格和地区可用性在正式接入时重新查阅 OpenAI 官方开发文档，并以用户账号实际可用模型为准。本资料包没有固定模型名、报价或对现有额度可用多久的保证。

参考：[API key 安全建议](https://help.openai.com/en/articles/5112595-best-practices-for-api-key-safety)。个人 key 不共享，不在安装包中包含开发者 key。用户自行配置的本机凭据需要检查实际存储方式。
