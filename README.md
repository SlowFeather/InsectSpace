# InsectSpace

支持团结引擎 1.10.4 微信小游戏和 Unity 6.6 Web 开发的项目框架。此阶段交付的是**能启动、可验证、可分组开发的工程底座**，不是已完成的 MMO 或业务原型。

## 终端联机 MUD

Windows 开发环境，.NET 10 SDK。双击 [tools\Start-InsectSpaceAll.cmd](tools/Start-InsectSpaceAll.cmd) 启动或复用后台角色服，同时打开 GM 和客户端两个终端。玩家已在线时不会再登录。也可以在两个终端分别运行：

```cmd
tools\Start-InsectSpaceServer.cmd
tools\Start-InsectSpace.cmd
```

默认三端连接同一台 `127.0.0.1:17779` 本机单角色开发服。GM 输入 `/s`、`/b` 读取玩家 1 的实时资料。服务端保存剧情、关系、资质、钱包、背包和蛊虫；重启继续，连接失败不会退回离线。不是生产账号或公网服务。

没有母包时先运行一次 `tools\Start-InsectSpace.cmd Build`。现有母包使用 `tools\Start-InsectSpace.cmd Patch` 或游戏内 `:patch` 更新。仓库启动的角色服在重连时重新校验[第一章脚本](client/unity/InsectSpaceClient/Assets/InsectSpace/Content/Data/mud_chapter_01.json)，只改文字可用 `:reload` 试读。热更客户端不会替换服务端代码。见[章节编写约定](design/narrative/MUD-Prototype.md#章节脚本)。

第一章《山雨初晴》以玩家的第一人称讲述。联机新角色由本机角色服随机取两字名，分配并保存 8 位展示 UID。旧档保留林砚，离线预览不显示联机 UID。常用命令固定在标题下方第二行。上方**系统提示区**连续逐字播放剧情，获得物品、查询结果和战报直接显示。回车立即读完本段，空格快进到下一处抉择。

下方**玩家操作区**从第一句旁白起就显示角色状态、元石和背包，试招时另显战斗状态。选项只在需要操作时出现，看到 `>` 即可输入编号、中文原文或英文词。此时用 `PgUp` / `PgDn` 翻阅上方记录，`h` 查看分组指令，`l` 重看场景。

**开窍**：服务器预定一次止步数、资质和元海，玩家选择路线，水中用 `step` 或 `stride`，花海用 `step` 或 `press`。快进不会代走。完成仪式到近岸才正式开窍。

**客户端菜单**：`H` 帮助、`B` 背包、`S` 属性、`G` 蛊虫、`Z` 杀招、`L` 环顾、`Q` 退出。元石常驻下方状态区，仍可用 `W` 查询。输入单个字母后回车，不区分大小写，保留 `/b`、`／B` 等写法。自由回答时也会优先识别这些快捷键。其他指令如 `/r` 关系、`/v` 存档状态和 GM 快捷指令仍带斜杠。

开窍后状态栏显示资质和空窍容量；背包预览前三件道具，持有蛊虫时另列一行。`属性 / stats` 查看角色，`关系 / relations` 查看信任与约定，`行囊 / bag` 查看全部道具，`元石 / stones` 和 `蛊虫 / gu` 可单独查询。

**离线预览**：`tools\Start-InsectSpace.cmd -Offline` 使用原 `UserData/mud-progress.json`。只有离线预览可用 `/j 4` 跳到暗河、`/j 10` 进入试招或 `new`、`new confirm` 清档。离线档不会上传。

首次发给测试者用 `.artifacts/client-test/InsectSpace-MUD-*.zip`，解压到可写目录后在终端运行 `.\Start-InsectSpace.cmd`。以后只需发送 `Patch` 输出的补丁 ZIP。详见 [分发、回滚与脚本测试](docs/Native-Validation.md#本机-mud-客户端测试)。

## 服务器与 GM 终端

默认 GM 通过当前系统用户的命名管道连接角色服。GM 发放后客户端输入 `/b` 或 `/s` 即可查看。操作号可跨重启防重：

```cmd
tools\Start-InsectSpaceServer.cmd -Commands "/gi 30001 10 @food-01;/gg 1001 2 @gu-01;/b" -Json
```

重复打开会复用已有角色服，退出 GM 不停后台服。`Background` 只开后台服，`Status` 查后台 PID；`GM`、`-Commands` 和 `-Json` 只连接，不自动开服。`Serve` 在前台开服并附带 GM。`Offline` 是隔离的内存 GM，`Workshop` 是旧版工作坊。详见 [GM 指令与存档](docs/Server-GM.md)。

## 编辑器快速启动

1. 首次运行 `./tools/Initialize-Client.ps1 -Engine Tuanjie` 创建共享源码链接；用 **Tuanjie 1.10.4 / 2022.3.62t16** 打开 `client/tuanjie/InsectSpaceClient`，或用 **Unity 6.6 / 6000.6.3f1** 打开 `client/unity/InsectSpaceClient`。不要用不同引擎升级同一个目录。
2. 执行菜单 `InsectSpace > Foundation > Open Bootstrap Scene`。
3. 点击 Play。Console 应出现 `FOUNDATION_READY modules=8 tables=4`。
4. 默认本地烟雾配置会显示 **LOCAL MUD** 单主页；角色属性、剧情对话和临时月光试招都在同一页。打开 `InsectSpace > Foundation > Runtime Status` 可查看启动状态、表数量和高/中/低画质切换。

剧情自动推进到选择处。点击选项或输入编号、原文，石阶闲谈和课后复盘也可自由回答。`跳过` 只略过旁白，`回顾` 重读最近跳过的段落，`关系` 查看信任、约定和已知信息。LOCAL 编辑器或开发构建可点“测试进度”，或输入 `跳转 7` 比较赴约与失约、`跳转 10` 直接试招。选择预设会重建并保存当前本机进度，详见 [MUD 节点表](design/narrative/MUD-Prototype.md#测试进度)。

首次成功编译后会自动生成启动场景和必要设置。启动场景是斜向俯视的灰盒，不代表最终美术品质；原 SampleScene 保留，团结使用 `.scene`，Unity 使用 `.unity`。

默认是明确标识的 **LOCAL SMOKE / LOCAL MUD**：真实初始化 GF / YooAsset、读取真实 Luban 二进制表、通过独立热更程序集入口注册 8 个业务模块，并执行底座空战斗 smoke。随后单页 MUD 原型使用章节对话和既有整数帧月光战斗规则进行本机演示；演示角色、战斗与奖励不写正式存档，不伪装成在线角色或服务端结算。编辑器模式不执行原生 HybridCLR 注入。

## 工具命令

蛊虫组合与流派：运行 `./tools/Run-LocalServer.ps1 -LocalEconomy -EconomyConsole`，停止 Unity Play 后运行 `./tools/Start-GuPathDemo.ps1`。提供首批 43 条一至五转凡蛊目录、出处、六槽组合、服务端所有权/转数校验与流派判定，支持真实 TCP 重连和战斗换装锁定。配置、操作和边界见 [流派系统](docs/Gu-Paths.md)，资料见 [凡蛊索引](docs/Gu-Catalog-Sources.md)。

蛊虫养炼与 NPC 坊市：配置表位于 `design/luban/GuWorkshop/Tables`，运行 `./tools/Build-WorkshopTables.ps1` 生成客户端/服务端表，再运行 `./tools/Start-WorkshopDemo.ps1`。流程为购买蛊虫/食料/炼材、喂养、单炼/合炼和六槽组合；服务器按业务时间计算饥饿并以事务处理概率、材料和实例。四张表已启用内部原型默认值，可直接修改 JSON 后重新导表；当前月光蛊/小光蛊商店、食料、炼材和月芒蛊合炼路线均为可调整的联调数值，不代表最终平衡。字段和扩展方式见 [蛊虫养炼配置](docs/Gu-Workshop.md)。

养炼网络验收：`./tools/Test-WorkshopDemo.ps1` 使用明确标记的 TEST ONLY 临时表，通过 Unity TCP/KCP 检查购买、喂养、炼制、合炼、重连和幂等重试；不会写入正式配置。

竖屏集市与 NPC 入口：运行 `./tools/Start-WorldNavigationDemo.ps1`，使用约 38° 的透视斜俯视镜头探索 3D 集市。支持 NPC 自动寻路、点击地面、键盘和触屏摇杆接管；靠近后点击交互进入坊市、喂养或炼蛊页面，返回地图保留位置。养炼连接本地 TCP 服务，移动为明确标注的 LOCAL NavMesh 原型；见 [世界客户端](docs/World-Client.md)。

转数与随机资质：运行 `./tools/Run-LocalServer.ps1 -LocalEconomy -EconomyConsole`，停止 Unity Play 后运行 `./tools/Start-CultivationDemo.ps1`。支持服务端一次随机开窍、一至九转识别、突破门槛与 TCP 重连；客户端不能指定资质或转数。当前为内存联调，经验/试炼通过明确的本地控制台演示。规则、协议与验收见 [转数与资质](docs/Cultivation.md)。

元石/仙元石通讯：运行 `./tools/Run-LocalServer.ps1 -LocalEconomy -EconomyConsole`，在已打开的 Unity 6 工程停止 Play 后运行 `./tools/Start-EconomyDemo.ps1`。提供真实 TCP 钱包/房间准入、KCP 资源帧重放与断线恢复、战斗储备托管/返还、空窍仙元消耗和大世界即时扣款；可用 `./tools/Test-EconomyDemo.ps1` 验收完整网络闭环。当前为单玩家资源房间、内存存储和模拟充值的本地联调，暂不接 MySQL/Redis。规则、协议和操作见 [经济通讯](docs/Economy.md)。

新人教学与现场演示：打开 Unity 6 工程后运行 `./tools/Start-ClientDemo.ps1`，进入含 12 个主题的中文交互实验室。覆盖启动、模块、配置、资源、平台门禁、大厅网络、角色、AOI、确定性战斗、任务、画质和热更边界；未接入后端的部分明确标注 LOCAL。完整讲解步骤、预期结果、练习与测试命令见 [客户端功能 Demo](docs/Client-Demos.md)。

Unity 浏览器开发：`./tools/Run-Web.ps1 -Build`。该命令在隔离工程构建 WebGL Development Player，再启动仅监听本机的 HTTP 服务。浏览器版明确标为 **LOCAL WEB DEVELOPMENT**，使用内置资源与已编译玩法，不代表微信 SDK、在线传输或 Unity 6 原生热更验证。完整操作与边界见 [双引擎开发](docs/Dual-Engine.md)。

草地渲染样板：打开 Unity 6 工程后运行 `./tools/Start-MeadowShowcase.ps1`，预览带骨骼待机动画的 KayKit 法师、程序化草地与风动画。`-Quality 0|1|2` 选择草量，`-TacticalGrid` 显示仅用于构图的六边形网格。启动前先保存场景并停止 Play；这是本地画面研究。来源、重建入口、截图与验证见 [Unity 6 渲染样板](docs/Rendering-Showcase.md)。

人物与云雾画风研究：运行 `./tools/Start-HeroCloudStudy.ps1 -Preset Mist -Quality 1`，预览 Mixamo 自动绑定的银发人物、程序化草地、手绘式积云与迷雾。右下角可切换晴天/黄昏/夜晚/迷雾。模型归属、同机位对照、复建与验证见 [人物、积云与迷雾渲染研究](docs/Hero-Cloud-Study.md)。

在仓库根目录使用 PowerShell 7；服务端和独立测试使用 .NET 10 SDK：

```powershell
./tools/Build-Tables.ps1                  # 真正的 Luban 4.5.0 导表，生成客户端和服务端代码/数据
./tools/Test-Architecture.ps1             # 核心校验和、程序集依赖方向、确定性代码检查
./tools/Test-Foundation.ps1               # .NET 回归 + 真 TCP/KCP 回环 + 服务端启动
./tools/Test-ClientEnvironment.ps1        # 双引擎配置、源码链接与平台隔离
./tools/Invoke-Unity.ps1 -Engine Unity -Action EditMode -TimeoutSeconds 1200
./tools/Invoke-Unity.ps1 -Engine Unity -Action PlayMode -TimeoutSeconds 1200
./tools/Invoke-Unity.ps1 -Engine Unity -Action Web -TimeoutSeconds 1800
./tools/Run-Web.ps1                       # 本机浏览器预览，Ctrl+C 停止
./tools/Invoke-Unity.ps1 -Action Prepare  # 隔离副本：团结真实导入/编译/生成场景
./tools/Invoke-Unity.ps1 -Action EditMode
./tools/Invoke-Unity.ps1 -Action PlayMode
./tools/Invoke-Unity.ps1 -Action Artifacts # 编译热更 DLL，并构建 YooAsset Core 包
./tools/Invoke-Unity.ps1 -Action Native -TimeoutSeconds 1800 # 独立工程：项目内工具链、IL2CPP 母包及真实启动
./tools/Invoke-Unity.ps1 -Action NativePatch # 不重建母包，通过本机 HTTP 发现并加载新代码包
./tools/Start-InsectSpace.ps1 -Action Build  # 后台构建 Windows Development 客户端、热更包并导出本机测试 ZIP
./tools/Start-InsectSpace.ps1 Patch          # 保留母包，编译/验收 Core 补丁，输出小 ZIP
./tools/Start-InsectSpace.ps1 Run            # 默认动作，在当前终端进入 LOCAL MUD
./tools/Start-InsectSpace.ps1 Run -Offline -Commands '跳转 10;月刃;撤退;退出' # 仅在可覆盖离线进度的副本运行
./tools/tests/Test-MudConsole.ps1 -Installed # 终端分区及隔离端口一键联机
./tools/tests/Test-MudTest.ps1                      # 独立解压副本：终端交互、坏包拒绝、重启、回滚
./tools/Invoke-Unity.ps1 -Action MiniGame  # 团结 MiniGame 目标托管编译，不代表微信原生导出
./tools/Invoke-Unity.ps1 -Action MiniGameNative -TimeoutSeconds 1800 # 真正的 MiniGame WASM 导出，不等于微信转换/真机
./tools/Test-MiniGameExport.ps1           # 导出文件、平台、版本与代码 payload 完整性
./tools/Invoke-Unity.ps1 -Action WeChatNative -TimeoutSeconds 1800 # 官方微信 SDK 转换；未配置 AppID/CDN 时只验产物
./tools/Test-WeChatExport.ps1             # 小游戏子包、JSON、资源和 Brotli WASM 一致性
./tools/Run-LocalServer.ps1               # 本机 TCP 7777 / KCP 7778 诊断主机，Ctrl+C 停止
```

新机器导表前运行 `./tools/Build-Tables.ps1 -Install`，或传入 `-LubanPath`。编辑器路径可通过 `-Editor` 或对应 `INSECTSPACE_*_EDITOR` 环境变量指定。`Invoke-Unity` 默认仍选团结，使用 `.artifacts/unity/ValidationClient`；Unity 使用 `.artifacts/unity6/ValidationClient`，不会把构建配置写回正在打开的原工程。

`Native` 需要 Windows IL2CPP 支持、MSVC 与 Windows SDK，并首次下载固定提交的原生源代码；只安装到验证工程的 `HybridCLRData`，不替换全局编辑器。普通业务开发不需要每次运行原生验证。`Artifacts` 同时构建 `WorldCommon` 常规资源包。细节见 [原生验证](docs/Native-Validation.md)。

微信导出位于 `.artifacts/unity/ValidationClient/HybridCLRData/MiniGameValidation/WeChat/minigame`。
可用环境变量 `INSECTSPACE_WECHAT_APPID`、`INSECTSPACE_WECHAT_CDN` 提供项目自己的 AppID 和 HTTPS 资源根地址；
未提供时保持空值，不使用示例身份。`webgl/StreamingAssets` 需要部署到所配置 CDN 的 `StreamingAssets` 路径。
小游戏导出/转换已经通过；微信开发者工具和真机运行需要真实项目配置与设备，不属于当前的“已验证”记录。

## 工程边界

| 目录 | 用途 |
| --- | --- |
| `vendor/upm` | 固定版本 GF、HybridCLR、YooAsset 包 |
| `vendor/dotnet` | 同一 GF 发布版的服务端/测试 DLL |
| `shared` | 契约、模块生命周期、会话、确定性战斗、传输适配 |
| `client/engine-projects.json` | 两种引擎的版本、工程路径、共享源码目录与允许动作 |
| `client/tuanjie/InsectSpaceClient` | 团结微信工程；独立设置/场景/URP 14，共享业务源码 |
| `client/unity/InsectSpaceClient/Assets/InsectSpace/Runtime` | AOT 启动、资源、代码注入、平台边界 |
| `client/unity/InsectSpaceClient/Assets/InsectSpace/HotUpdate` | 热更业务，各组在 Modules 子目录工作 |
| `client/unity/InsectSpaceClient/Assets/InsectSpace/Rendering` | URP 适配、相机与画质 |
| `design/luban` | 唯一配置源，策划维护定义与表 |
| `server` | 本地验证主机、服务端生成表、后续服务拆分边界 |
| `docs` | 架构、团队边界、发布门禁、验收记录 |

GF 核心沿用参考项目 `GameFramework` 的 **1.0.0-alpha.7 预编译 SDK**，不复制或修改其核心源码。当前工程没有对参考工程的运行时绝对路径依赖。

## 先读这些

- [整体架构](docs/Architecture.md)
- [MUD 单页原型与素材整理](design/narrative/MUD-Prototype.md)
- [玩家剧情与长期世界设计](design/narrative/README.md)（内部策划：九幕二十四章、主支线、服务器活动、修炼与经济）
- [团结微信与 Unity Web 双引擎开发](docs/Dual-Engine.md)
- [分组开发与核心维护](docs/Team-Ownership.md)
- [热更与资源发布](docs/Hot-Update.md)
- [资源句柄与分包使用](docs/Resource-Ownership.md)
- [世界表现与移动接口](docs/World-Client.md)
- [大厅与战斗连接生命周期](docs/Session-Lifecycle.md)
- [微信发布门禁](docs/WeChat-Release-Gates.md)
- [微信平台适配](docs/WeChat-Platform.md)
- [渲染方向与预算](docs/Rendering.md)
- [实际验证记录](docs/Validation.md)
- [MiniGame 原生验证](docs/MiniGame-Validation.md)
- [原始需求完成度核验](docs/Completion-Audit.md)

**范围声明：**已验证编辑器与 Windows IL2CPP 的真实启动、AOT 注入、同母包远程代码更新和常规资源生命周期；另已完成 MiniGame 原生 WASM 导出及浏览器启动、官方微信 SDK 原生转换和产物一致性检查。微信 SDK 传输适配已落地，但真机传输/缓存仍待验证；账号鉴权、生产集群、真实 AOI 广播、技能/奖励逻辑和生产发布系统没有冒充完成。发布构建保留 smoke/平台审核门禁；开发验证不是微信上线验收。
