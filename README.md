# Connection 2.0 for Windows x64

[Download Connection.exe](https://raw.githubusercontent.com/naveen924611/Connection/v2.0.0/release/Connection.exe) · [Version history](https://github.com/naveen924611/Connection/tags)

Use the 2.0 executable on **both PCs**. Quit 1.x first. The new discovery and permissions protocol requires one new pairing. Old display approvals never grant screen or keyboard access. Keep the EXE in a stable folder, especially if you opt in to starting at sign-in.

Connection uses Windows 10/11 x64 and .NET Framework 4.8. The app runs in the signed-in user session without a cloud service, account or internet connection. Only the PC **creating an extra monitor** needs the Parsec Virtual Display Adapter. Viewing and controlling an existing monitor work without that driver. Run as a regular user. Start with 720p on an i3 with 8 GB or choose 1080p Adaptive. CPU capture, compression and display work without dedicated graphics. GPU display and adaptive capture can use supported integrated graphics.

## First connection

1. Open both apps and keep both home windows visible. Join the same trusted local network or use Wi-Fi Direct below. Both sides discover peers automatically. Each name includes the first eight characters of its device ID.
2. Choose a computer under **Nearby computers**. Leave **Remember PC and auto-reconnect extension** checked to save the pairing. Select the operation below.
3. On the PC sharing its display, compare the six digits with the requesting PC. If they match and you own or fully trust the other PC, choose **Accept and trust all three permissions**. This grants future extension, screen viewing and mouse/keyboard control without further prompts while Connection is running and the desktop is unlocked. For narrower access, use **Accept checked**. Choose **Allow once** on the sharing PC or uncheck Remember before requesting to avoid saving a new grant.
4. Each owner decides what others may do **on that owner's PC**. To allow access in the other direction without another pairing, open **Trusted devices → Permissions** there, compare the saved ID with the other PC's ID and select the permissions to grant. The other option is to accept the first reverse request.

| Goal | Where to click | Result |
| --- | --- | --- |
| Extend a laptop onto a TV desktop | On the desktop select the laptop and click **Use this PC as a second screen** | The laptop creates an extra desktop. Move a window with Win+Shift+Right or drag it to the saved side. |
| Watch the other screen | Select the other PC and click **View screen** | Opens a view-only copy of the monitor chosen on the sharing PC. |
| Operate the other PC | Select the other PC and click **Remote control** | Click the remote application inside the viewer, then use your mouse, wheel and keyboard. The owner sees an **End session** bar. |

Choose the monitor on the sharing PC in the **Share** list before the session. Control can affect the signed-in user's entire desktop. The monitor selector determines what is visible and is not a security boundary. Only grant control to someone you would let use your computer. Leave unrelated private content closed. To change modes with one PC, stop its current session first. Use **Ctrl+Shift+F10** on the sharing PC or click **End session** to disconnect. Sharing refuses to start if the stop shortcut is unavailable. Login, secure prompts and elevated input are outside the supported scope. See [Windows input restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput).

## Automatic reconnect and revocation

- A remembered extension reconnects after a Wi-Fi interruption, wake or reopening the app. For automatic startup, check **Start in tray at Windows sign-in** once on **each** PC. This setting is optional and local to the current Windows user. Both PCs must be signed in, unlocked, running Connection and on a reachable local link.
- The receiver looks for the saved identity even after its IP changes. Retry intervals increase to 16 seconds. After an interrupted stream the host can keep the virtual monitor for 10 seconds to reduce window movement. After a longer outage Windows may rearrange windows. A new session starts with a full frame.
- **Stop**, closing a viewer, or **Pause** on an extension suspends automatic connection on that PC. Choose **Resume** there to re-enable it. **Pause** applies to extension only. **Minimize to tray** keeps the app available. Double-click the tray icon to reopen it. Quit to stop the local app.
- Screen sharing and control require an intentional request each session. Previously granted actions start without approval popups, including while the sharing PC's app is in the tray. They do not restart on their own after a dropped connection. Only one existing monitor can be shared or controlled on the host at a time.
- **Trusted devices → Permissions** changes the allowed actions and saved extension settings. **Forget device** revokes one PC. **Forget all** clears all 2.0 trust on this computer. Both end affected sessions. A forgotten peer must obtain fresh approval to access this PC. To remove saved records on both ends, forget the device on both computers.
- Device permissions are protected under the current Windows user. Do not copy the local identity or device store to another PC. The app broadcasts its Windows name and a public identity fingerprint for nearby discovery. Only run Connection on networks you trust.

## Wireless setup

- Same Wi-Fi: join the same trusted network (wired desktops supported). Avoid guest isolation.
- Router-free: on the host choose Start Wi-Fi Direct. Keep the app open. On the receiver choose Join Wi-Fi network and join the displayed Connection network with the displayed password. Stay connected without internet. This experimental mode uses Windows PowerShell and Wi-Fi Direct legacy group support. Turn off Mobile Hotspot if creation fails. Stop Wi-Fi Direct after disconnecting.

If no PC appears, check for guest-network isolation and allow Connection on the trusted local network for UDP 48629 and TCP 48628. Keep the firewall enabled. Wi-Fi Direct needs Windows to maintain or rejoin the group. After a group is recreated its credentials can change. Automatic app reconnect starts once the local link is available.

## Test performance on the two PCs

Choose 1080p Adaptive on the host and leave GPU display enabled on the receiver. After connecting, let the display settle for a few seconds. Keep the monitor visible while you drag a window around and scroll a text document for 30 seconds. Repeat with CPU capture or 720p to compare. Test one screen first, then add more.

- **F7** on the receiver shows or hides the monitor, including in fullscreen. The host shows live statistics in its connection window.
- **Record CSV** or **F9** starts and stops recording on the selected computer. **Logs** opens `%LOCALAPPDATA%\Connection\Metrics`. Press F9 on both for detailed timings from each endpoint. The host log also includes the most recent receiver FPS, CPU, memory and p95 frame gap sent over the encrypted session. No images, IP addresses or pairing keys are written to these logs.
- **FPS** counts new image updates sent by the host or distinct image frames painted by the viewer per sampling interval. Cursor-only messages, unchanged screen heartbeats and repeated repaints are excluded. Idle FPS may fall to zero.
- **RTT** is the Windows estimate of TCP round-trip time in milliseconds. It excludes display scanout and is not a measurement of input-to-photon latency. Unsupported estimates show n/a or -1 in CSV. See [Windows TCP_INFO](https://learn.microsoft.com/en-us/windows/win32/api/mstcpip/ns-mstcpip-tcp_info_v0).
- **p95 gap** measures the slow end of frame spacing. At 60 FPS, a steady stream delivers one frame every 16.7 ms. Large gaps during sustained motion indicate stutter. Check CPU, network RTT and send versus paint FPS alongside it.
- **CPU** is the app's share of all logical processors. **RAM** is process working set in MiB. They include all screens in the process. Mbps measures the image payload. Timings include waiting for the desktop on capture and may include UI scheduling on decode. GPU paint time measures submission and buffer swap.

## More than one remote display

Each receiving PC can start its own extension. Choose a free placement under **Extend** on the host before pairing each screen. Use the saved device's **Permissions** to adjust its placement or quality later. Positions include left, right, above, below and Windows layout. Simultaneous screens share system and network capacity and require virtual driver support. A single pair of PCs has one active session at a time.

## Viewer and TV controls

The receiver starts maximized with a normal title bar. Restore to resize or move it to the TV. The viewer preserves the desktop aspect ratio. The diagonal size of a TV does not determine its resolution. The highest stream size is 1920 x 1080 even on a 4K TV.

- F11 or a double-click outside control mode toggles full screen. Esc first returns to the window.
- F6 toggles CPU and GPU display. The title indicates which renderer is active. Unsupported devices fall back to CPU automatically.
- F8 adds a 3% inset at each edge for a TV that crops the desktop. Press again to remove it.
- F5 requests a new complete picture on the next acknowledgement.
- Minimize pauses host capture once acknowledged. Restore requests a fresh picture.
- Esc in windowed mode, X or Alt+F4 disconnects the viewer.
- Ctrl+Q quits the app on this PC. The receiver uses its own keyboard for these shortcuts.

In control mode double-clicks go to the remote application. Use F11 for fullscreen. The viewer reserves its own shortcuts. Unfocused windows do not forward input. Clicking outside the picture does not target the remote desktop.

## Tests and limits

This is an unsigned test build. There is no audio, clipboard sync or file transfer. Use the same version on both computers. The local tests cover encrypted synthetic frames, ten automatic reconnections with saved identities, mismatched identity rejection, simulated mouse/keyboard delivery, release of held input, saved pauses, permission reduction and revocation. Normal user input was not injected on a live desktop during these tests. Test physical Wi-Fi, remote typing, sleep/wake and sign-in on your own pair before relying on it.

Run `Connection.exe --pair-test`, `--discovery-test` and `--test` separately from an unlocked Windows desktop. They use temporary device records and local test traffic. Redirect stdout and stderr when using the GUI executable. Run `.\check.ps1 quick` for a 1080p text benchmark or `.\check.ps1 paint` for CPU and GPU painting. `Connection.exe --display-test --1080p` temporarily creates a real virtual display. Add `--cpu` for CPU capture. Run display-changing tests only after closing existing sessions.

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
