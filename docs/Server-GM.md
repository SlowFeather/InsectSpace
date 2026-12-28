# InsectSpace 本机测试服与 GM

需要 .NET 10 SDK。在仓库根目录使用 `tools\Start-InsectSpaceServer.cmd` 或 `.\tools\Start-InsectSpaceServer.ps1`。在 `tools` 目录内则直接用 `.\Start-InsectSpaceServer.cmd`。两个入口的参数相同。

已有母包时，双击 `tools\Start-InsectSpaceAll.cmd` 即可开服并同时打开 GM 和客户端。它先校验客户端，再通过 GM 管道确认角色服就绪。已有客户端在线时拒绝重复登录。原窗口为 GM，另一窗口为游戏；各自 `/q` 不会停掉后台服。`-ServerPort` 指定双方共用的角色服端口，`-Port` 仅指定客户端临时资源端口。一键入口的 `-Commands` 只交给客户端，自动测试时不开第二个窗口。

| 启动动作 | 行为 |
| --- | --- |
| 默认、`Run`、`运行` | Windows 下双击或直接运行即可进入 GM；端口空闲时自动启动后台角色服，已有服务则直接连接 |
| `Ready` | 一键入口使用。启动或复用本机角色服，返回 GM `/s` 状态 JSON，不连接游戏 TCP |
| `GM` | 只连接已有角色服；`Run` 使用 `-Commands`、`-Json` 或 PowerShell 管道传入 `.ps1` 时也不会自动开服 |
| `Serve / 联调` | 前台启动角色服并附带 GM，退出时停服，保留存档 |
| `Background / 后台` | 编译并启动无窗口的本机角色服，监听就绪后返回终端 |
| `Offline` | 只在当前进程运行临时 GM，退出清空 |
| `Workshop` | 旧工作坊 TCP/KCP 内存服及同进程 GM，不加载 MUD 存档 |
| `Status / 状态` | 只查看本仓库后台进程、PID 和日志路径，不启动服务 |
| `BuildBackground / 构建后台` | 只生成可双击的 Windows 无控制台版，不监听端口 |
| `Build / 构建` | 只编译。后续可用 `-NoBuild` 跳过编译 |
| `Validate / 验证` | 读表、执行 20 帧模拟验证，不监听端口 |
| `Help / 帮助` | 只显示启动器参数 |

## 无窗口联调

双击 `Start-InsectSpaceServer.cmd` 后等 GM 显示玩家状态，就能打开客户端。`/q` 只关闭这个 GM，后台角色服继续运行。只需要开服时用 `Background`。`BuildBackground` 只生成 `.artifacts\mud-server\17779\InsectSpace.Server.exe`，直接双击 EXE 时使用构建目录内的章节脚本和默认端口。仓库启动器会指定仓库章节脚本，客户端 `:reload` 后服务端校验并重读。服务端代码变化需先关闭原进程再构建。

在已打开的终端里也可以这样启动或查状态：

```cmd
tools\Start-InsectSpaceServer.cmd Background
tools\Start-InsectSpaceServer.cmd Status
tools\Start-InsectSpaceServer.cmd -Commands "/s;/b"
tools\Start-InsectSpace.cmd
```

```powershell
.\tools\Start-InsectSpaceServer.ps1 后台 -NoBuild
.\tools\Start-InsectSpaceServer.ps1 状态
```

停服可在任务管理器按 `Status` 的 PID 结束对应的 `InsectSpace.Server.exe`。重复启动不会替换进程。启动日志在 EXE 同目录的 `server.log`，出现 `LOCAL_SERVER_READY` 表示就绪；启动失败请检查 `SERVER_FAILED`。旧日志不代表仍在运行。

默认 `127.0.0.1:17779`，三个命令都可传 `-ServerPort 18779` 另开一组测试。每个端口一个固定角色，存档是 `%LOCALAPPDATA%\InsectSpace\LocalMud\<端口>\player-1.isp`，同目录有单写锁。备份时先停服；版本不兼容、校验失败会拒绝启动。新游戏连接会接替旧连接，GM 查询不会挤掉游戏。管道仅限当前系统用户；本机开发用户受信任，没有生产鉴权，不得暴露到公网。

## 键盘操作

联机新角色初始未开窍、0 元石。选择旧物后得到 20 元石，登记后再得 35。仙元石到游戏中期才开放，第一章不开启，开窍也不发放。客户端和 GM 的 `/b`、`/w`、`/s` 只显示元石，GM `-Json` 保留 `xianYuanShi` 用于核对服务端余额。

首次读取含旧版 10 枚模拟充值的 v1 角色档时，角色服校验存档后一次性清除该赠送，原档留在同目录 `player-1.isp.v1-*.bak`。不重置剧情、预定资质、元石或物品，其他余额不扣减。详见[存档迁移](ADR-0008-Mud-Authority.md)。

GM `/s` 显示姓名、8 位展示 UID、客户端在线或离线、剧情位置、境界和背包概况。客户端离线时仍可查存档；单独打开 GM 不算玩家上线。`-Json` 状态含 `displayName`、`uid`、`clientConnected` 和 NPC 关系。展示 UID 不替代本机服内部 `playerId`。`/b` 显示元石、随身剧情物品、材料及蛊虫实例。GM 可提前开窍用于测试，使用同一个预定结果，不会重抽。命令区分定义 ID 和玩家持有的实例号。英文不区分大小写。

**快捷指令**：`/b` 背包、`/s` 状态、`/g` 蛊虫、`/w` 元石、`/i` 道具、`/c` 目录、`/h` 或 `/?` 帮助、`/q` 退出。`/c 月光` 可筛选目录。半角 `/` 和全角 `／` 均可。

发放示例：`/gi 30001 10` 发 10 份月兰花瓣，`/gg 月光蛊 2 @case-1` 发两只月光蛊，`/gs 50` 发 50 元石。快捷指令在键盘、`-Commands` 和 JSONL 会话中相同，和完整指令共用操作号。

| 中文 | 英文 | 结果 |
| --- | --- | --- |
| `帮助` | `help` 或 `?` | 查看指令 |
| `状态` | `status` 或 `1` | 境界、元海、钱包及战斗状态 |
| `背包` | `bag` 或 `2` | 道具数量、蛊虫实例、饱食和装备状态 |
| `目录` | `catalog` 或 `3` | 显示可发放的定义 ID。可用 `catalog gu`、`catalog item` 或 `目录 月光` 筛选 |
| `元石`、`道具`、`蛊虫` | `stones`、`items`、`gu` | 分项查看 |
| `发道具 月兰花瓣 10` | `give item 30001 10` | 增加 10 份食料。`30002` 为月华石 |
| `发蛊 月光蛊 2` | `give gu 1001 2` | 获得两个独立实例。`1002` 为小光蛊，`2001` 为月芒蛊 |
| `发元石 50` | `give stones 50` | 增加测试元石，不做充值 |
| `开窍` | `awaken` | 由服务端按规则开窍，不能重复抽资质 |
| `喂养 1`、`炼化 1` | `feed 1`、`refine 1` | 传入实例号，按养炼表消耗食料或元石。炼化可能失败、毁蛊 |
| `装备 1 2`、`卸下` | `equip 1 2`、`unequip` | 替换或清空整套装备，遵守转数、炼化和同系列限制 |
| `退出` | `quit` 或 `exit` | 结束当前终端，不影响独立后台服 |

发道具、发蛊时可用名称或 ID，数量默认 1。目录来自服务器实际加载的[养炼表](Gu-Workshop.md)，只有已配养炼规则的蛊才能创建实例。GM 发放不扣款，蛊虫初始未炼化、按表饱食；即使可以提前持有，炼化和装备仍受境界限制。每种道具最多 9999 件，蛊虫最多 64 只。超限整笔拒绝。资源战斗锁定期间不能发放。

## 联调与自动化

```cmd
tools\Start-InsectSpaceServer.cmd -Commands "give gu 1001;give item 30001 10" -StayOpen
```

客户端下一次行动或查询即读取最新结果。在线期间 GM 发放道具或蛊虫成功后，下一次回包会单列本次获得的名称和数量，如 `【系统提示】获得 月兰花瓣 x 3`。操作失败、重复操作号重放和重连不重复提示，离线发放可在登录后用 `/b` 查询。

`Workshop` 才是原有临时工作坊（诊断 7777/7778、工作坊 7779、战斗 7780/7781），和 `Offline` 一样起始 100 元石、10 枚标有“模拟”的仙元石，退出清空，均不参与持久角色服存档。

`Start-InsectSpace.cmd -Offline` 使用独立离线剧情。GM 不修改客户端 `UserData`，旧客户端联调档不导入。没有 TCP GM 端口或玩家发奖指令。

```powershell
.\tools\Start-InsectSpaceServer.ps1 -Commands '发蛊 月光蛊 2 @case-1;give gu 1001 2 @case-1;bag' -Json |
    ConvertFrom-Json

'give stones 50', 'give item 30002 3', 'bag', 'quit' |
    .\tools\Start-InsectSpaceServer.ps1 -Json | ConvertFrom-Json
```

- `-Commands` 按英文或中文分号分隔，依次执行，首个失败返回非零，之前成功的操作不回滚。默认执行完退出；`-StayOpen` 继续接收键盘或标准输入。
- AI 可保持一个 `Start-InsectSpaceServer.cmd -Json` 进程，标准输入每行一条命令，读取一行 JSON 后再发送下一条。字段为 `mode`、`ok`、`code`、`message`、`data`、`replayed`。标准输入遇错仍可查询；`quit` 后关闭输入流，或直接发送 EOF。脚本应检查每条 `ok` 及进程退出码。
- 发放指令末尾可附 `@操作号`。同一角色重试相同类型、定义和数量返回原成功回执及 `replayed=true`；参数不同返回 `IdempotencyConflict`。未带操作号的两次发放分别生效。持久化角色服跨重启保留回执；超时后先查状态，不会自动重发。

离线回归：`.\tools\Test-Foundation.ps1 -GmOnly` 和 `.\tools\tests\Test-InsectSpaceServer.ps1 -CliOnly`。去掉 `-CliOnly` 还会在独立端口构建并验证后台版、自动开服和重复连接，无需停止日常使用的后台服。默认完整 Foundation 回归会启动网络测试。
