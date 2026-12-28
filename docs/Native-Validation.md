# 原生与远程补丁验证

日期：2026-09-30。此工作流验证 **Windows IL2CPP**，不是微信原生导出或真机认证。

## 复现

```powershell
./tools/Invoke-Unity.ps1 -Action Native -TimeoutSeconds 1800
./tools/Invoke-Unity.ps1 -Action NativePatch
```

第一步在 `.artifacts/unity/ValidationClient` 中安装项目本地工具链，生成裁剪 AOT 元数据、桥接及泛型引用，编译 Gameplay，构建 Core/WorldCommon，生成 Development Player，并启动该 Player 验证。Player 中 `editorSimulate`、`localSmokeMode` 均关闭；会话保持 SignedOut，不伪装成登录。

第二步只编译带 `INSECTSPACE_NATIVE_PATCH` 验证标记的 Gameplay 并构建新 Core 包，不调用母包构建。临时 HTTP 服务仅监听 `127.0.0.1`。同一个 Player 冷启动后发现新版本、下载变更资源、注入元数据、执行新 DLL，并再次验证预制体/场景生命周期。服务和 Player 都会在脚本结束或失败时退出。

本机 HTTP 配置只接受 Windows Development IL2CPP Player 的显式验证参数；普通编辑器/生产配置仍要求 HTTPS，fallback 地址也执行同样校验。

## 本机 MUD 客户端测试

从已打开的 CMD 或 PowerShell 操作，不需要手动打开编辑器。CMD 用 `tools\Start-InsectSpace.cmd`，PowerShell 用下面的入口，动作与参数相同：

```powershell
tools\Start-InsectSpace.cmd Build   # 首次生成 Windows 母包、Core 补丁、完整 ZIP
tools\Start-InsectSpace.cmd Patch   # 同母包下打新的 Core ZIP，选为下次启动版本
tools\Start-InsectSpaceAll.cmd      # 仓库开发机：开服、GM 和客户端
tools\Start-InsectSpaceServer.cmd Background  # 本机角色服
tools\Start-InsectSpace.cmd         # 默认 Run，使用已打包的客户端，不调用 Editor
tools\Start-InsectSpace.cmd -Offline # 独立预览
.\tools\Start-InsectSpace.ps1 运行 -Commands '/l;/s;/b;/w;/g;/r;/v;/q'
```

**开发机**：构建使用 PowerShell 7、项目锁定的团结编辑器及 Windows IL2CPP 工具链。可传 `-Editor <Tuanjie.exe 路径>` 或设置 `INSECTSPACE_TUANJIE_EDITOR`。首次从 PowerShell 7 成功打包后，本机 `.artifacts/client-test/pshome` 记录该运行时目录，方便 CMD/Windows PowerShell 找不到 `pwsh` 时转交构建。`Build`/`Patch` 在隔离副本用隐藏批处理执行，不能和其他使用同一隔离工程的构建并行。`Patch` 更新 Gameplay 和 Core 资源，包括[第一章脚本](../design/narrative/MUD-Prototype.md#章节脚本)和已生成的配置表。改章节 JSON 不用导表，改 Luban 表先导表；AOT、原生依赖或随包 WorldCommon 变更要重新 `Build`，再分发完整包。

**测试机**：使用 Windows x64 和 Windows PowerShell 5.1 或 PowerShell 7。解压可信的 `.artifacts/client-test/InsectSpace-MUD-native-patch-<id>.zip` 到可写目录，在该目录终端里运行 `.\Start-InsectSpace.cmd`。不要直接双击 Player。`帮助 / help` 列出指令，`环顾 / look` 重看选项；`行囊 / bag`、`元石 / stones`、`蛊虫 / gu` 随时查看本机教学预览。`退出 / quit` 或结束标准输入会关闭后台进程。`-Commands` 用分号分隔，执行完自动退出。交互模式显示短版本号；`-Commands` 保留完整版本号。重定向、脚本模式或设置 `NO_COLOR=1` 时不着色。

交互终端由同目录的 `MudConsole.cs` 渲染。系统提示区在原有段落时长内逐字显示剧情，回车补齐当前段，空格快进到选择处。收物提示、查询和战报直接显示。玩家操作区保留当前状态和选项，出现 `>` 时用 `PgUp` / `PgDn` 回看记录。重定向和 `-Commands` 保持纯文本，不等待动画，只在选项处消费命令。例如在独立测试副本运行 `.\Start-InsectSpace.cmd Run -Offline -Commands "token;family;promise;steady;ford;step;step;step;press;press;focus;help elder;wait;relations;quit"`。不要在需要保留进度的包中执行测试跳转。

`.\tools\tests\Test-MudConsole.ps1` 验证旧版 `MUD/1` 文本的面板分区、快进、试招和中文折行；加 `-Installed` 另用临时角色服和现有母包检查一键启动及重连。启动器代码随仓库 `Apply` / `Patch` 或完整包同步，不从 Core ZIP 加载。

**默认联机**：先用 `tools\Start-InsectSpaceServer.cmd Background` 开服，再用 `tools\Start-InsectSpace.cmd` 启动客户端。另开 `tools\Start-InsectSpaceServer.cmd` 输入 `/s` 或 `/b`。三端的 `-ServerPort` 默认 17779；客户端旧参数 `-CultivationPort` 是别名，不再支持旧服的一次性开窍协议。客户端全程保持连接，服务端保存行动结果；开窍隐藏信息不会在登录时下发。旧工作坊服不能替代角色服，连接失败不回退。

联机存档见[服务器与 GM](Server-GM.md)。`-Offline` 才读取 `UserData/mud-progress.json`。旧 `mud-server-<端口>.json` 不读取、不上传、不删除。跳转、清档等测试操作只允许在离线预览使用。

启动器动作支持 `运行 / Run`、`构建 / Build`、`热更 / Patch`、`打包 / Package`、`安装 / Apply`、`状态 / Status`。其中 `Build`、`Patch`、`Package` 仅仓库可用。首次升级三端版本须退出旧启动器，用仓库的 `Patch` 或 `Apply <补丁路径> -PackagePath <已有包目录>` 同步启动脚本。不会从补丁 ZIP 加载启动脚本。仓库外独立测试需要配套新版启动器和本机角色服，或显式 `-Offline`。

输入 `/h` 查看[快捷指令](../design/narrative/MUD-Prototype.md#叙事与选择)。联机必须收到 `MUD/1 <版本> shortcuts authority` 握手。旧版 Core 仅在显式离线预览中使用。

| 操作 | 效果 |
| --- | --- |
| 在仓库终端输入 `:热更` 或 `:patch` | 后台编译，原生补丁验收和终端试跑都通过后切换。构建失败时交互会话明确报错，仍停留在原版本。 |
| 在已运行的客户端输入 `:安装 "D:\测试包\新补丁.zip"` 或 `:apply "D:\测试包\新补丁.zip"` | 校验并安装补丁，再重启后台 Player。只传 `Patch ZIP:` 提示的 `Patches/native-patch-<id>.zip`，不用解压。 |
| 在包目录执行 `.\Start-InsectSpace.cmd Apply "D:\测试包\新补丁.zip"` | 只安装。已运行的会话输入 `:重载 / :reload` 再切换；回滚同样用 `Apply` 指向保留的旧补丁。 |
| `.\Start-InsectSpace.cmd Status` | 显示当前版本及所在目录。仓库工具可以用 `-PackagePath <已解压目录>` 指定运行或更新目标。 |

**进度与失败边界**：切换版本会重启后台 Player。联机从服务器节点续播；离线自动保存到 `UserData/mud-progress.json`。试招中的帧不跨会话恢复。`新旅程` 后再输入 `新旅程 确认` 才会删除离线进度；选择测试预设会替换当前离线进度。每次启动先核对母包 `GameAssembly.dll`、版本、清单和 ZIP 各资源项 SHA-256。资源只在冷启时通过 `127.0.0.1:18089` 提供（冲突可传 `-Port 18091`）。确认请求过 Core.version、实际版本和注入的 Gameplay SHA 后才进入终端。失败不回退到内置旧代码，排查包目录 `Logs/mud-*.log`。完整包和补丁都未签名，只能使用可信测试产物。

`-insectspace-local-test` 只适用于 Windows Development IL2CPP 的 batchmode、本机资源和独立的本机命令端口，不能与 `-insectspace-validate`、微信、后端登录模式混用。隐藏 Player 使用 `-nographics`；Presentation 将联机行动交给 `MudServerLink`，离线才执行本地 `MudPrototypeSession`。正式发布、LAN/CDN、微信传输与真机验收不在此范围。

`./tools/tests/Test-MudTest.ps1` 默认解压最新完整包到独立目录，先安装 `current` 指向的补丁，从开场验证当前章节文本、关系、试招、重启、错误母包和损坏 ZIP 拒绝。原始 ZIP 已清理时用 `-Installed` 复制现有 Player 和启动器到验证目录，不复制存档，不验收完整包内容。显式传 `-FullZip <完整包>` 可检查原包；传 `-PatchZip <同母包另一版补丁>` 则从原包读到桥头再换版，检查续玩与回滚。记录位于 `.artifacts/validation/mud/test-*/`。

## 固定来源

`Install-NativeToolchain.ps1` 使用 HybridCLR 8.5.0 包自身的 2022-tuanjie 对应版本，并核对 Git 提交：

| 源 | 版本 | 提交 |
| --- | --- | --- |
| focus-creative-games/hybridclr | v8.5.0 | f67c0de1b5f1a8cc844807fab4c92a03b3a3cb63 |
| focus-creative-games/il2cpp_plus | v2022-tuanjie-8.3.0 | ea1bec1fbd5e7585e59fc98486821cd0d398751c |

源 checkout 保持 pristine，在独立 overlay 中组装，再由 SDK Installer 复制到验证工程的 `HybridCLRData/LocalIl2CppData-WindowsEditor`。不修改安装目录、不替换参考项目工具链。

## 防误用

- `Native` 只允许固定隔离工程、团结 2022.3.62t16、Windows64 和 Development 输出。
- 原生母包记录框架 AOT C#、asmdef、link.xml 和 SDK lock 的源码指纹；`NativePatch` 检测到变化时要求先重建母包。
- 补丁构建前后、运行前后核对原生 `GameAssembly.dll` SHA；不以重新构建母包假装代码热更成功。
- Loader 在注入前确认 Gameplay 未预装入 Player，并校验母包标识、目标、协议及每份 payload SHA。
- AOT 元数据先于 Gameplay 注入；一旦开始注入，失败或版本切换必须重启进程。
- `playerBuildId` 是兼容标识，不是密码、签名或权限证明。生产 CI 仍需要签名、审批、防回滚和兼容矩阵。

## 证据

`.artifacts/validation/unity-Native.log`、`native-player.log`、`unity-NativePatch.log`、`native-patch-player.log`、`native-patch-result.json`。

成功标记包括 `NATIVE_CODE_LOADED`、`FOUNDATION_READY modules=8 tables=4`、`CONTENT_LIFECYCLE_PASSED`、`NATIVE_VALIDATION_PASSED`；补丁日志还须包含 `GAMEPLAY_REVISION native-patch-002` 和实际发现的新版本。

验证使用 `-nographics`。Null 图形设备下的 shader 不支持日志不能作为画面质量或 GPU 兼容结论；本脚本验证的是运行时与内容链路。真实渲染和微信真机仍需独立验收。
