# Connection 1.5 | Offline Windows x64 GUI

Quit older versions and run version 1.5 on both PCs (Windows 10/11 x64, .NET Framework 4.8). Host on this laptop with its existing Parsec Virtual Display Adapter. No receiver driver, account, installer, script files or internet needed. The stream works locally without a dedicated GPU. Compression, motion detection and decoding use the CPU. When supported, Windows DXGI captures the host screen and OpenGL displays it on the receiver.

## Wireless setup

- Same Wi-Fi: join the same trusted network (wired desktops supported). Avoid guest isolation.
- Router-free: on the host choose Start Wi-Fi Direct. Keep the app open. On the receiver choose Join Wi-Fi network and join the displayed Connection network with the displayed password. Stay connected without internet. This experimental mode uses Windows PowerShell and Wi-Fi Direct legacy group support. Turn off Mobile Hotspot if creation fails. Stop Wi-Fi Direct after disconnecting.

## Start sharing

1. Host: Extend this PC > choose 1080p Adaptive for the TV > Start sharing. Choose 720p for lower resource use. For CPU-only, select 720p or 1080p CPU capture and uncheck Use GPU for display on the receiver. Windows may still use integrated graphics internally. While waiting, the host broadcasts its Windows name once per second on eligible private IPv4 Wi-Fi and Ethernet adapters. The key stays off the discovery channel.
2. Receiver: Use as second screen > select the discovered name > Connect. Compare the six digits on both screens and click Accept on the host only if they match. No number needs to be typed. The host remembers approved receivers by default. Uncheck Remember approved devices before sharing for one-time approval of new devices. Forget all devices clears saved approvals. A trusted receiver can reconnect while sharing is active. Both PCs need this version. The device signing key is protected by Windows under the current user profile.
3. Move a window with Win+Shift+Right. Use the host keyboard and mouse. Use Stop sharing on the host to disconnect.
4. If no host appears, check both laptops share a wireless subnet and broadcasts are allowed. Allow the app only on trusted networks (receiver inbound UDP 48629, host inbound TCP 48628). Do not disable the firewall or forward ports.

## Viewer and TV controls

The receiver starts maximized with a normal title bar. Restore to resize or move it to the TV. The viewer preserves the desktop aspect ratio. The diagonal size of a TV does not determine its resolution. The highest stream size is 1920 x 1080 even on a 4K TV.

- F11 or double-click toggles full screen. Esc first returns to the window.
- F6 toggles CPU and GPU display. The title indicates which renderer is active. Unsupported devices fall back to CPU automatically.
- F8 adds a 3% inset at each edge for a TV that crops the desktop. Press again to remove it.
- F5 requests a new complete picture on the next acknowledgement.
- Minimize pauses host capture once acknowledged. Restore requests a fresh picture.
- Esc in windowed mode, X or Alt+F4 disconnects and returns to the main window.
- Ctrl+Q quits the app on this PC. The receiver uses its own keyboard for these shortcuts.

If an older version is open, Esc in its viewer disconnects. Close the Connection main window on both PCs and start the new executables. Only version 1.5 peers appear in the new discovery list. Existing saved trust still works.

## Limits and diagnostics

The app requests a 720p or 1080p extra display and can switch Windows to Extend. It never intentionally falls back to primary-screen capture. Start with one active display. Windows may move windows when the monitor disappears. No audio, remote input or automatic reconnect. Only use with a trusted peer. This is an unsigned test build. Wireless pairing, two-PC rendering and i3 resource usage still need physical testing.

Connection.exe --test checks encrypted loopback and edge tiles. Connection.exe --display-test briefly attaches a virtual display, renders a colored window, verifies the decoded color over loopback and releases the display. Use only on the host.

The host shows capture mode, updates sent per second and approximate image payload Mbps. When the desktop is static, low update counts are expected. The numbers do not measure TV refresh. Resource limits use logical processors, physical memory, load on both computers and elapsed processing time. One frame may be in flight while another is being prepared. Every reused 32-pixel motion tile is compared to its previous source. Exposed areas use PNG or JPEG. Full images handle large changes and periodic resynchronization.

Run check.ps1 perf for the repeatable 1080p text drag and scroll benchmark. This compares local encoding and decoding with the previous tile algorithm, excluding capture, network and presentation. Connection.exe --display-test --1080p runs a moving-window test over loopback. Add --cpu to disable GPU capture. The app is a GUI executable, so redirect stdout and stderr to inspect the results.

Run check.ps1 to test mixed DPI, moving patches, viewer controls and encrypted loopback. Rebuild into the release folder using build.ps1 with Connection.cs, Home.cs, Viewer.cs, Pair.cs, Performance.cs, Presenter.cs, Duplication.cs, Motion.cs, CaptureBuffer.cs, Group.ps1 and Probe.cs. The virtual adapter interface reference is https://github.com/nomi-san/parsec-vdd/blob/master/core/parsec-vdd.h . No runtime download or web request is made.




