# Connection 1.8 | Offline Windows x64 GUI

[Download Connection.exe for Windows x64](https://github.com/naveen924611/Connection/raw/refs/heads/main/release/Connection.exe) or browse [version tags](https://github.com/naveen924611/Connection/tags). Copy the same EXE to both PCs. Quit the old version with Ctrl+Q before starting the update.

Use Windows 10/11 x64 with .NET Framework 4.8. The host requires an installed, working Parsec Virtual Display Adapter. The driver is not included. No receiver driver, account, installer, script files or internet needed. The stream works locally without a dedicated GPU. Compression, motion detection and decoding use the CPU. When supported, Windows DXGI captures the host screen and OpenGL displays it on the receiver.

## Wireless setup

- Same Wi-Fi: join the same trusted network (wired desktops supported). Avoid guest isolation.
- Router-free: on the host choose Start Wi-Fi Direct. Keep the app open. On the receiver choose Join Wi-Fi network and join the displayed Connection network with the displayed password. Stay connected without internet. This experimental mode uses Windows PowerShell and Wi-Fi Direct legacy group support. Turn off Mobile Hotspot if creation fails. Stop Wi-Fi Direct after disconnecting.

## Start sharing

1. Host: Extend this PC > choose 1080p Adaptive for the TV > Start sharing. Choose 720p for lower resource use. For CPU-only, select 720p or 1080p CPU capture and uncheck Use GPU for display on the receiver. Windows may still use integrated graphics internally. While waiting, the host broadcasts its Windows name once per second on eligible private IPv4 Wi-Fi and Ethernet adapters. The key stays off the discovery channel.
2. Receiver: Use as second screen > select the discovered name > Connect. Compare the six digits on both screens and click Accept on the host only if they match. No number needs to be typed. The host remembers approved receivers by default. Uncheck Remember approved devices before sharing for one-time approval of new devices. Forget all devices clears saved approvals. A trusted receiver can reconnect while sharing is active. A 1.8 host can also use a 1.7 viewer. The device signing key is protected by Windows under the current user profile.
3. Move a window with Win+Shift+Right. Use the host keyboard and mouse. Use Stop sharing on the host to disconnect.
4. If no host appears, check both laptops share a wireless subnet and broadcasts are allowed. Allow the app only on trusted networks (receiver inbound UDP 48629, host inbound TCP 48628). Do not disable the firewall or forward ports.

## Test performance on the two PCs

Choose 1080p Adaptive on the host and leave GPU display enabled on the receiver. After connecting, let the display settle for a few seconds. Keep the monitor visible while you drag a window around and scroll a text document for 30 seconds. Repeat with CPU capture or 720p to compare. Test one screen first, then add more.

- **F7** on the receiver shows or hides the monitor, including in fullscreen. The host shows live statistics in its connection window.
- **Record CSV** or **F9** starts and stops recording on the selected computer. **Open logs** opens `%LOCALAPPDATA%\Connection\Metrics`. Press F9 on both for detailed timings from each endpoint. The host log also includes the most recent receiver FPS, CPU, memory and p95 frame gap sent over the encrypted session. No images, IP addresses or pairing keys are written to these logs.
- **FPS** counts new image updates sent by the host or distinct image frames painted by the viewer per sampling interval. Cursor-only messages, unchanged screen heartbeats and repeated repaints are excluded. Idle FPS may fall to zero.
- **RTT** is the Windows estimate of TCP round-trip time in milliseconds. It excludes display scanout and is not a measurement of input-to-photon latency. Unsupported estimates show n/a or -1 in CSV. See [Windows TCP_INFO](https://learn.microsoft.com/en-us/windows/win32/api/mstcpip/ns-mstcpip-tcp_info_v0).
- **p95 gap** measures the slow end of frame spacing. At 60 FPS, a steady stream delivers one frame every 16.7 ms. Large gaps during sustained motion indicate stutter. Check CPU, network RTT and send versus paint FPS alongside it.
- **CPU** is the app's share of all logical processors. **RAM** is process working set in MiB. They include all screens in the process. Mbps measures the image payload. Timings include waiting for the desktop on capture and may include UI scheduling on decode. GPU paint time measures submission and buffer swap.

## More than one remote display

1. Choose a free position on the host before sharing. Right, left, above and below align a new screen beside the primary display. Windows layout leaves placement to Windows.
2. Once the first receiver connects, click **+ Add screen** on the host. Choose a different position and start sharing in the new window. Connect the next receiver. Only one session waits for a connection at a time. Each active stream has its own stop button.
3. Keep any Wi-Fi Direct group open for the duration. Extra outputs require driver support and share CPU, graphics and wireless capacity. Adding or removing a screen can interrupt capture briefly. Connection retries GPU capture after a layout change. If Windows moves an existing screen, reconnect that session.
4. If you use one desktop with two physical monitors, open a viewer instance per screen. Restore and drag each viewer to its intended display before pressing F11. A single physical TV has one panel.

## Viewer and TV controls

The receiver starts maximized with a normal title bar. Restore to resize or move it to the TV. The viewer preserves the desktop aspect ratio. The diagonal size of a TV does not determine its resolution. The highest stream size is 1920 x 1080 even on a 4K TV.

- F11 or double-click toggles full screen. Esc first returns to the window.
- F6 toggles CPU and GPU display. The title indicates which renderer is active. Unsupported devices fall back to CPU automatically.
- F8 adds a 3% inset at each edge for a TV that crops the desktop. Press again to remove it.
- F5 requests a new complete picture on the next acknowledgement.
- Minimize pauses host capture once acknowledged. Restore requests a fresh picture.
- Esc in windowed mode, X or Alt+F4 disconnects and returns to the main window.
- Ctrl+Q quits the app on this PC. The receiver uses its own keyboard for these shortcuts.

If an older version is open, Esc in its viewer disconnects. Close the Connection main window on both PCs and start the new executables. Versions 1.7 and 1.8 use the same discovery and display protocol. Update the host first. Existing saved trust still works.

## Limits and diagnostics

The app requests a 720p or 1080p extra display and can switch Windows to Extend. It never intentionally falls back to primary-screen capture. Start with one active display. Windows may move windows when the monitor disappears. No audio, remote input or automatic reconnect. Only use with a trusted peer. This is an unsigned test build. Wireless pairing, two-PC rendering and i3 resource usage still need physical testing.

Connection.exe --test checks encrypted loopback and edge tiles. Connection.exe --display-test briefly attaches a virtual display, renders a colored window, verifies the decoded color over loopback and releases the display. Use only on the host.

The host shows capture mode, updates sent per second and approximate image payload Mbps. When the desktop is static, low update counts are expected. The numbers do not measure TV refresh. Resource limits use logical processors, physical memory, load on both computers and elapsed processing time. The host allows up to two outstanding updates and waits for feedback before the next capture after a 64 KiB or larger message. Every reused region is compared to its previous source. Windows XPRESS compresses repetitive pixels losslessly. PNG and JPEG handle other patches. Detailed photos and full-motion video may lose detail. The viewer updates only the affected GPU texture region and can decode while the GPU presents. Full images handle large changes and periodic resynchronization.

Run `check.ps1 perf` for the local 1080p text benchmark comparing tile-only and motion modes. It excludes capture, network and presentation. Run `check.ps1 paint` to compare CPU scaling paths and full versus partial GPU uploads on this machine. Connection.exe --display-test --1080p runs a moving-window test over loopback. Add --cpu to disable GPU capture. The app is a GUI executable, so redirect stdout and stderr to inspect the results.

## Build, test and publish

From PowerShell in the repository root, run `.\build.ps1` to build `release\Connection.exe` with the Windows .NET Framework compiler. Run `.\check.ps1` for pixel, motion, window, GPU and encrypted loopback checks. For a host release also run the virtual display tests in both capture modes. The app stays offline during use.

For a new version, update the assembly and UI versions, increment the discovery protocol if compatibility changes, then build and commit the reviewed source and release EXE together. Run `.\publish.ps1` from a clean main branch to retest, tag the committed version, push main and the tag together and verify the remote hashes. It uses local Git authentication. Existing version tags are never replaced.

## 1.8 latency changes and local tests

The host now checks nearby motion when the pointer and window move by different amounts. Vertical scrolling reuses matching rows inside a tile. Small lossless changes no longer schedule a full refresh by themselves. GPU capture restores only the previous changed area when alternating buffers.

Run `.\check.ps1 quick` for the 1080p text benchmark. In consecutive runs with the same workload on this laptop, the following results excluded capture, transmission and presentation. The pointer jitter test offsets the cursor estimate by up to three horizontal and two vertical pixels.

| Test | 1.7 median encode + decode | 1.8 median encode + decode | 1.7 mean payload | 1.8 mean payload |
| --- | ---: | ---: | ---: | ---: |
| Scroll | 9.78 ms | 9.69 ms | 15,253 B | 8,807 B |
| Drag | 9.05 ms | 7.42 ms | 614 B | 614 B |
| Drag with pointer jitter | 36.37 ms | 10.53 ms | 273,202 B | 614 B |

The encrypted loopback check also compares limits of one and two outstanding messages at a simulated 24 ms reply delay. One run delivered 32.1 and 52.2 ordered messages/s respectively. This isolates feedback timing using small test messages. Actual TV latency, Wi-Fi throughput and frame rates during sustained motion need a two-PC test.

## 1.7 test results

On an i7-1255U with Intel Iris Xe, the last four one-second receiver samples of a 1080p moving-window test were 60.1, 60.3, 58.8 and 59.3 FPS. Initial setup was slower. This used an encrypted loopback stream with a windowed viewer. The CPU-only 1080p capture test decoded 27 updates/s. Two concurrent 1080p virtual outputs with separate encrypted streams also passed a local smoke test. Switching layouts briefly reduced FPS. Actual performance on another computer, Wi-Fi and the TV will vary.

Use `.\check.ps1 session` to run the live loopback benchmark or `.\check.ps1 dual` for the two-screen test. Start with one active screen and close any other sessions first. These tests temporarily create and remove real virtual displays. Both endpoints and test windows run in one process, so resource metrics include all three. `Connection.exe --layout-test` tests the four positions and cleanup.

## 1.6 test results

On an i7-1255U with Intel Iris Xe, one 1080p moving-window run over encrypted loopback delivered 49.9 decoded updates/s with DXGI and 24.8 with CPU capture. A 320 x 320 GPU update took a median 0.40 ms to submit and swap versus 1.87 ms for a full 1080p upload. CPU scaling to 1600 x 900 measured 3.54 ms versus 13.19 ms with the previous GDI+ path. These short local runs do not measure wireless latency, physical TV refresh or performance on an i3.

The virtual adapter uses the [Parsec VDD interface](https://github.com/nomi-san/parsec-vdd/blob/master/core/parsec-vdd.h). The GPU path uses [Windows Desktop Duplication](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/desktop-dup-api).
