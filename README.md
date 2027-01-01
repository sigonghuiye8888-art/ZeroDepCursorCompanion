![demo](docs/demo.gif)

# Zero-Dep Windows 桌面伴侣渲染引擎

零依赖、单文件、双击即用的 Windows 桌面伴侣（二次元/Q版角色案例）：纯净系统箭头 + 透明穿透悬浮窗角色，指针与角色解耦，弹簧物理跟随、点击互动、静止待机小剧场。

## 核心亮点
- 零环境编译：系统自带 csc.exe，纯 C# 5.0 无 XAML，无 dotnet/MSBuild/VS 依赖
- 本模板极简几何素材 Release 包仅约 130 KB；高清 18 帧复杂角色基准案例实测单 exe 2.26 MB / zip 2.34 MB（素材全部内嵌）
- 60–144Hz GPU 渲染与 8–12fps 帧动画解耦
- Win32 穿透/DPI/光标托管/单实例全套底层处理
- 试错沉淀为 Agent Skill，新角色照 SOP 复用

## v2.0 核心升级
- **紧致小窗体 + 硬件位移**：由全屏透明窗改为固定 260×260 DIP 紧致小窗体，角色与全部粒子/特效约束在窗内；移动时以缓存 DPI 系数（`TransformToDevice`）换算物理像素，经 Win32 `SetWindowPos(SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE)` 移动窗口，将 DWM 透明合成面积削减 95% 以上，根治 >144Hz 高分屏笔记本掉帧。
- **零卡顿渲染**：保留 `RenderingTime` 去重；`BitmapImage`/`Brush`/`Pen` 初始化后全部 `Freeze()`，`BitmapScalingMode=Linear`；托盘帧率档位「自动 / 锁 120 FPS / 锁 60 FPS」（`Stopwatch` 门控）；FPS 文本每 0.3 秒才重建一次，杜绝高刷下逐帧字符串分配的 Gen0 GC 微卡顿。
- **三种行为模式**：跟随鼠标（Follow，二阶弹簧阻尼 + 左右转向）、固定位置（Pinned，待机动画 + 视线跟光标）、窗口停靠（Perch，100ms 轮询前台窗口顶边并过滤自身/最小化/Cloaked/桌面任务栏/全屏窗口，顶边不足时回落任务栏上缘）。
- **热键与 Alt 拖拽甩飞**：`Ctrl+Alt+P` 全局热键一键切换跟随/固定（退出 `UnregisterHotKey`）；按住 Alt 悬停角色临时解除鼠标穿透并显示虚线抓手，拖拽松手按最近 4 帧速度判定甩飞（重力 + 空气阻力 + WorkArea 四边弹性反弹），落地自动定点，松开立即恢复穿透。
- **趣味互动（零新增 PNG）**：摸头飘矢量爱心、连续戳烦躲边缘偷看、低电量慵懒 `Zzz` 与插电闪电、25/45 分钟番茄钟安静陪伴与到点飞中央提醒，全部矢量绘制或复用现有 18 帧。
- **注册表零文件持久化**：模式、归一化固定坐标（相对 WorkArea 比例，防换屏跑丢）与帧率档位写入 `HKCU\Software\ZeroDepCursorCompanion`，无外部配置文件。

## 项目模块结构（src/，纯 C# 5.0，零外部依赖）
| 模块 | 职责 |
|---|---|
| `src/AssemblyInfo.cs` | 程序集元数据，版本 2.0.0.0 |
| `src/Win32Native.cs` | 全部 Win32 P/Invoke、结构体与常量封装 |
| `src/SettingsStore.cs` | 注册表 `HKCU\Software\ZeroDepCursorCompanion` 配置读写 |
| `src/PhysicsEngine.cs` | 行为状态机、弹簧阻尼、甩飞重力反弹、窗口停靠坐标计算、粒子/矢量特效与互动检测 |
| `src/Program.cs` | 260×260 紧致小窗体、渲染循环、托盘菜单、全局热键与生命周期兜底 |

`build.bat`（纯 ASCII）自动收集 `src\*.cs` 写入 `@build.rsp`，交系统 `csc.exe` 编译；`package.bat` 输出 `dist\ZeroDepCursorCompanion-v2.0.zip`。

## 系统架构
```
[素材流水线] 绿/洋红幕出图 -> AI前景抠图+空洞填充 -> Despill去边 -> 双底验收
      |
[编译打包]   build.bat(纯ASCII) -> csc.exe @build.rsp -> /resource内嵌 -> 单exe
             package.bat -> Compress-Archive -> 分享zip（模板约130KB，基准案例2.34MB）
      |
[运行时]     260x260紧致窗 + SetWindowPos硬件位移 + RenderingTime去重
             GetCursorPos -> DIP换算 -> 弹簧阻尼积分 -> 帧动画(8-12fps)
             模式 Follow/Pinned/Perch + Ctrl+Alt+P + Alt拖拽甩飞 + 托盘菜单
```

## 技术栈选型对比
| 方案 | 体积/依赖 | 问题 | 结论 |
|---|---|---|---|
| Python+PySide6/PyInstaller | 大、需装依赖 | 打包运行库冗余、冷启动慢、易触发杀软误报 | 放弃 |
| Electron | 运行时上百 MB | 与轻量伴侣定位冲突 | 放弃 |
| 纯 C# 5.0 WPF + 系统 csc | 模板包约 130 KB（基准案例 exe 2.26 MB / zip 2.34 MB）、零安装 | 语法锁 C# 5.0 | 采用 |

## 工程难点速览
- 抠图穿衣：防撞色幕布 + AI 前景 + 空洞填充，禁阈值魔棒
- DPI 飘移：物理像素与 DIP 严格换算
- 同帧双积分：RenderingTime 去重 + dt 钳制
- 光标托管：SetSystemCursor 临时替换，SPI_SETCURSORS 还原，异常兜底
- 脚本乱码：.bat 纯 ASCII，中文文件通配符引用

## Agent Skill 复用闭环
定型案例 -> 抽象 SOP/避坑表/模板骨架/验收清单 -> 新项目照抄换素材 -> 增量更新走备份+diff+确认 -> 检索命中核对。约束不退化，经验可迁移。

## 本机实测（Win11 / 1080p / 125% DPI / 144Hz）
exe 2.26 MB，zip 2.34 MB，冷启动 <1 秒；渲染约 143–144 FPS；待机 CPU 0.4% / 内存 74.9 MB，峰值 CPU 1.8% / 内存 75.6 MB；独立目录单 exe 正常运行。

## 本地实测闭环
build.bat 零错误零警告编译；RenderingTime 去重生效，144Hz 托盘 FPS 稳定贴合刷新率，消除 760 回调虚高。
