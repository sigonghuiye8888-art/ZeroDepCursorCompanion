![demo](docs/demo.gif)

# Zero-Dep Windows 桌面伴侣渲染引擎

零依赖、单文件、双击即用的 Windows 桌面伴侣（二次元/Q版角色案例）：纯净系统箭头 + 透明穿透悬浮窗角色，指针与角色解耦，弹簧物理跟随、点击互动、静止待机小剧场。

## 核心亮点
- 零环境编译：系统自带 csc.exe，纯 C# 5.0 无 XAML，无 dotnet/MSBuild/VS 依赖
- 本模板极简几何素材 Release 包仅约 130 KB；高清 18 帧复杂角色基准案例实测单 exe 2.26 MB / zip 2.34 MB（素材全部内嵌）
- 60–144Hz GPU 渲染与 8–12fps 帧动画解耦
- Win32 穿透/DPI/光标托管/单实例全套底层处理
- 试错沉淀为 Agent Skill，新角色照 SOP 复用

## 系统架构
```
[素材流水线] 绿/洋红幕出图 -> AI前景抠图+空洞填充 -> Despill去边 -> 双底验收
      |
[编译打包]   build.bat(纯ASCII) -> csc.exe @build.rsp -> /resource内嵌 -> 单exe
             package.bat -> Compress-Archive -> 分享zip（模板约130KB，基准案例2.34MB）
      |
[运行时]     CompositionTarget.Rendering(60-144Hz) + RenderingTime 去重
             GetCursorPos -> DIP换算 -> 弹簧阻尼积分 -> 帧动画(8-12fps)
             状态机 Follow/Click/Idle/Autonomous + 托盘菜单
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
