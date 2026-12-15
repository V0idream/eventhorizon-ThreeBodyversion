# 来源与授权边界

边界工作室于 2026-12-15 整理本分支。根目录 [LICENSE](../LICENSE) 使用与 [Preview27](https://github.com/V0idream/eventhorizon-ThreeBodyversion/tree/69e285cc33988372cf9673701d23531ce43487d8) 相同的 GPLv3 文本。项目基于 [Event Horizon](https://github.com/PavelZinchenko/event-horizon-main)。本分支使用实际修改后的 ModulesShared 源码，保留其独立许可证，而非指向旧快照的 gitlink。变更说明见 [版本说明](../README.md)。

- [ExpressionParser](ExpressionParser-MIT.txt)、[NVorbis](NVorbis-MIT.txt)、[Zenject](Zenject-MIT.txt) 的声明由工程原样保留。
- Native File Picker：工程 README 标为 v1.3.5；[原许可](https://github.com/yasirkula/UnityNativeFilePicker/blob/v1.3.5/LICENSE.txt) 与 [MIT 文本](NativeFilePicker-MIT.txt)。包含适配后的 C#；Android 插件按固定版原工程恢复，验证的是实际文件，不推定整个工程与该版本逐字一致。
- UniRx：[上游许可](https://github.com/neuecc/UniRx/blob/7.1.0/LICENSE)；[MIT 文本](UniRx-MIT.txt)。许可链接为通知依据，不代表核实了每个本地文件的上游发布标签。
- 上游源码与输入：[Event Horizon](https://github.com/PavelZinchenko/event-horizon-main/tree/7989912d6437cff244aa6d38ec1c31d0fc64b8bd)、[Modules](https://github.com/PavelZinchenko/event-horizon-modules/tree/58cfe74220b47ddd9ac728e22adc2283058fecdf)。保留其项目署名与 GPL-3.0 许可；第三方组件仍按各自条款使用。逐项来源路径、Git blob 和 SHA-256 见 [inputs-1.0.json](../tools/inputs-1.0.json)。工程历史署名见 [Original-Credits](Original-Credits.txt)，历史音源不作为本版新增音频的许可依据。
- 模组美术及四首 Boundary 配乐为本项目创作。本版的 56 段游戏音效由 [Kenney CC0 音频](Kenney-SFX-CC0.txt) 编辑、混合制成，不依赖旧版音效包。
- [Exo 2、Truetypewriter PolyglOTT、Noto Sans CJK SC](Fonts-OFL.txt) 和 [Hyperspace Bold](Hyperspace-OFL.txt) 采用 SIL OFL 1.1，详见 [Hyperspace 原始 OTF 来源](Hyperspace-Source.txt)。
- 中文副官语音参见 [来源](AdjutantVoice.txt) 及 [Apache-2.0](Kokoro-Apache-2.0.txt)，不随源码分发语音模型。工程中的 mod_pbxproj.py 亦保留原作者与 Apache-2.0 声明。
- Unity 和第三方开发包由注册表解析。[包许可和通知](Packages) 仅作对应版本的声明，不代表工具链、SDK 或其他第三方内容改用 GPL。
- 安装包随附的声明在 assets/ThirdPartyNotices 目录；源文件在 [BuildSupport](../BuildSupport/StreamingAssets/ThirdPartyNotices)。
