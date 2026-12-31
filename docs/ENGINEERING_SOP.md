# Engineering SOP (summary)
- Assets: solid backdrop with zero color clash, AI foreground matting, hole filling, despill, white+black dual-background acceptance. Action slots match state machine one-to-one.
- Build: pure C# 5.0, no XAML, system csc.exe + @build.rsp, resources embedded with action-directory prefix, .bat pure ASCII.
- Runtime: CompositionTarget.Rendering with RenderingTime dedup, dt clamp 0.05s, spring-damper follow, 8-12fps sprite animation decoupled from 60-144Hz rendering.
- Safety: click-through topmost window, DPI conversion, static Mutex, cursor hosting with SPI_SETCURSORS restore on exit/exception/session end, tray icon disposed on exit.
- Acceptance: empty-folder single-exe run, cursor restored after exit, measured FPS/CPU/memory recorded (no fabricated numbers).
