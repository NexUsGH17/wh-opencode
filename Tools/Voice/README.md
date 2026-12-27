# 构建和验证 WH-OP 本地朗读

Unity 的入口在 `Assets/Scripts/Ai/CompanionMode.cs`。 `YuReader.cs` 维护一个按需启动的子进程和队列。Python 用标准输入接收音色标识与 Base64 编码的 UTF-8 文本，向标准输出写入单声道 44.1 kHz 的 float32 样本。音高由 RMVPE 提取。两种底声为 Kokoro 53、49 号，均使用 yu01，检索强度 0.75、保护参数 0.33。

## 从现有发行资源重建

模型权重和运行库在 [v1.0 的 Windows 附件](https://github.com/NexUsGH17/wh-opencode/releases/tag/v1.0)中，Git 仓库只含代码和文档。需 Windows x64、Python 3.13 与 Unity 6000.6.10f1。只使用校验过的官方发行文件，避免从实际使用中的应用目录打包。

1. 先按仓库根目录的说明构建独立的应用和 OpenCode，用 `PackageBeta.ps1` 打包并解压到下方的 `build/WH-OP-v1.0`。
2. 对照 Release 提供的 SHA-256 核验主包和可选加速包。将两个包解压并合并到 `baseline/WH-OP-v1.0`。只构建 CPU 主包时可省略加速包。主包和加速包按各自清单取用文件。主包中不包含账号信息、密钥或聊天记录。
3. 从仓库根目录执行下列命令。stage.py 将源代码覆盖到全新目录的运行库上，不会写入基准版本。检查新的依赖、文档、归属和构建目录后再打包。

```powershell
python Tools/Voice/stage.py baseline/WH-OP-v1.0 build/WH-OP-v1.0 main/WH-OP-v1.0
python Tools/Voice/stage.py baseline/WH-OP-v1.0 build/WH-OP-v1.0 gpu/WH-OP-v1.0 --accelerator
python Tools/Voice/package.py main/WH-OP-v1.0 WH-OP-v1.0-Windows-x64.zip
python Tools/Voice/package.py gpu/WH-OP-v1.0 WH-OP-v1.0-Voice-GPU-Windows-x64.zip
```

打包脚本拒绝现有目标 ZIP、用户数据或大于 GitHub 限制的文件。打包后会重新读取 ZIP 的各个条目并验证 SHA-256。固定问候来自真实语音回归测试的输出，调整引擎后需先重新导出试听，再执行打包步骤。

## 运行库与测试

- 主包使用 CPython 3.13、Torch 2.14.1 CPU、ONNX Runtime 1.32.0、FAISS、HuBERT、RMVPE、RVC 和 Kokoro v1.1 zh。可选组件提供独立的 Torch 2.14.1 CUDA 13 运行库，放入 `WhaleVoicePack/Accelerator`。设置 `WHALE_VOICE_CPU=1` 会跳过加速组件。
- 本地更换底声模型时，使用 onnx 1.24.0 运行 `python prepare_kokoro.py <原始-model.int8.onnx> <输出-model.onnx>`，输入为 k2-fsa 的 Kokoro int8 多语言 v1.1 zh 导出。工具针对这一特定计算图，把 88 个量化卷积转换到浮点计算。yu01 权重和索引不变。
- 用 Unity 自带 Roslyn 编译 CheckVoice.cs、YuReader.cs 和 SpokenReply.cs，目标为 Mono。执行 `mono CheckVoice.exe <程序目录> <测试输出目录>` 验证前后台队列、合成、打断与预读。再用 `python preview.py <测试输出目录> <程序目录/WhaleVoicePack> <试听目录>` 导出两个固定问候的 PCM。测试只使用脚本内写明的短句。
- CheckVoiceMenu.cs 只用于测试构建。临时加入 Assets/Scripts 后构建，运行 `WhaleFocus.exe -batchmode -force-d3d11 -wfSmoke -wfWindowCheck -wfVoiceMenu` 验证菜单和预览文件。正式构建排除此脚本。场景需要图形设备。
- RVC 相关代码和模型的来源见 [语音说明](../../docs/Voice.txt) 与 [RVC 许可](RVC-LICENSE.txt)。各语音素材和第三方依赖保留独立许可。
