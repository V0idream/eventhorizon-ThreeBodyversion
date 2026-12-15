# 构建三体视界 1.0

## 1. 准备工程

需要 Python 3.10 或更高版本（仅标准库）、Unity 6000.0.75f1、同版本的 Android Build Support、SDK、NDK、OpenJDK，以及 Android SDK 平台 34。使用新目录，不复制旧工程的缓存、开发者凭据和用户设置。Windows 使用短路径。

本分支包含 15,452 项直接工程输入，另有 25 个随源模板与 757 个固定上游输入。新配乐、56 段 CC0 衍生音效及本项目美术直接随源提供；无须安装旧版、下载旧 APK 或旧音效。每个外部输入均按固定 Git 对象和 SHA-256 校验。

在工程目录的**旁边**分别准备 [event-horizon-main](https://github.com/PavelZinchenko/event-horizon-main/tree/7989912d6437cff244aa6d38ec1c31d0fc64b8bd)、[event-horizon-modules](https://github.com/PavelZinchenko/event-horizon-modules/tree/58cfe74220b47ddd9ac728e22adc2283058fecdf)。以下示例从工程根目录执行，Git 不自动转换换行，不递归拉取子模块。

~~~powershell
git -c core.autocrlf=false clone --no-checkout https://github.com/PavelZinchenko/event-horizon-main.git ../upstream-main
git -C ../upstream-main -c core.autocrlf=false checkout --detach 7989912d6437cff244aa6d38ec1c31d0fc64b8bd
git -c core.autocrlf=false clone --no-checkout https://github.com/PavelZinchenko/event-horizon-modules.git ../upstream-modules
git -C ../upstream-modules -c core.autocrlf=false checkout --detach 58cfe74220b47ddd9ac728e22adc2283058fecdf
python -B tools/prepare.py --main ../upstream-main --modules ../upstream-modules --verify-only
python -B tools/prepare.py --main ../upstream-main --modules ../upstream-modules
python -B tools/prepare.py --verify-only
~~~

每步成功后再进行下一步。在全新目录中首次检查应显示待恢复 782 项，写入后再检查应为 0。校验程序不下载、不覆盖已有文件、不启动 Unity。它验证文件字节，无法替代对所选仓库版本的确认。若文件缺失或校验失败，先检查检出处、换行规则和目录层级，不要跳过校验。清单仅针对首次打开 Unity 之前的工程。

Packages/manifest.json 与 packages-lock.json 固定依赖。首次解析需要能访问 Unity Registry、OpenUPM（Google EDM 1.2.187）及 Gradle 仓库，或具备对应版本的合法离线缓存。主工程使用已生成的 C#，无需重跑 T4。可选的生成器工程以 BuildSupport/Generators/*.in 提供，文件名去掉 .in 后分别放回 Assets/Modules/Database/.CodeGenerator/DatabaseCodeGenerator/ 和 Assets/Modules/GameSession/.CodeGenerator/CodeGenerator/，不属于 Android 导出的前置步骤。

## 2. 导出

下面是 PowerShell 示例。将 `$unity` 设为自己的 Unity 编辑器路径，并确认其 Android 工具链已正确配置。编辑器须关闭同一工程的其他实例。

```powershell
$unity = (Get-Command Unity.exe -ErrorAction Stop).Source
$oldFreeze = $env:TB_RELEASE_FREEZE_CONFIG
$env:TB_RELEASE_FREEZE_CONFIG = '1'
try {
    $arguments = @('-batchmode','-nographics','-quit','-projectPath',('"' + $PWD.Path + '"'),'-buildTarget','Android','-executeMethod','BoundaryAndroidRelease.Build','-logFile',('"' + (Join-Path $PWD.Path 'build-1.0.log') + '"'))
    $job = Start-Process -FilePath $unity -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($job.ExitCode -ne 0) { throw "Unity exit code $($job.ExitCode)" }
} finally {
    $env:TB_RELEASE_FREEZE_CONFIG = $oldFreeze
}
```

导出入口为 [BoundaryAndroidRelease.Build](Assets/Editor/BoundaryAndroidRelease.cs)。它验证版本、刷新资源索引、从原始声音重建 musicbundle，并按 EditorBuildSettings 里启用的场景构建 ARM64 APK。输出位置是 `Builds/Android/ThreeBody-EventHorizon-1.0.apk`，同名文件已存在时直接停止。只用当前开发设备自己的签名环境，仓库不含私钥。自行构建的包通常不能覆盖由其他密钥签发的安装包。请勿用卸载方式试验真实存档。

## 3. 复核

确认包名 com.threebody.EventHorizon、版本 1.0、版本代码 140111、内部构建号 2032、ARM64 和 Android API 23–34（最低 / 目标），再用 Android SDK 的 apksigner 与 zipalign 验证签名和对齐。

本分支提供实际构建用到的运行时代码和游戏资源。分发时将本机的编辑器入口、生成器路径、Gradle 模板及项目标识相关设置改为可移植形式，第三方开发包改由锁定的注册表版本解析。工具链、包解析、构建时间及本地签名均可能导致输出差异，不承诺逐字节相同的 APK。源代码与相应独立许可证见 [Notices](Notices/README.md)。
