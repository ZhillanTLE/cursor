# Cat Cursor

A ginger lion-cat that replaces the Windows mouse pointer. Personal project for Windows 10 and 11.

## Use it

- **Install:** run `CatCursor-setup.exe` from the [latest release](https://github.com/ZhillanTLE/cursor/releases/latest). It needs no administrator rights. Windows may warn about an unknown publisher, because the installer has no paid certificate.
- **First start:** a short introduction wakes him up, lets you try him and sets his size.
- **The window:** *Cursor* switches between him and the normal pointer and shows everything he can do; click a small cat to go through that animation frame by frame. *Settings* has his movement, autostart and updates. Close the window whenever you like: he carries on without it.
- **Normal pointer on/off:** `Ctrl+Alt+Shift+C`, or the tray menu.
- **Tray menu:** open the window, size, outline colour (presets, none or custom), pointer tip (arrow, dot, none), when he fades (never, over text, always), start with Windows (off by default), quit.
- **Pointer ever stuck?** *Settings, If stuck*, or run `CatCursor.exe --restore`. Signing out also resets it: only in-memory pointers are changed, never your saved scheme.

The arrow is the exact click point, the size of a normal pointer whatever his size; and it changes just as the Windows pointer does: link hand, text beam, spinner while something loads, help, precise, blocked, move, resize, pen, up arrow, location and person. He stays a step behind it and goes see-through over text, so he never sits on what you are reading.

| You do | He does |
|---|---|
| Move | Walks one paw at a time, in step with the distance; runs when you go fast |
| Left click | Pounces, with a ripple |
| Right click | Pounces with his other paw, with hearts |
| Middle click | Somersault |
| Drag | Clamps on and stretches |
| Scroll | Paddles his blue ball up or down |
| Zoom in (the + pointer, or `Ctrl` and scroll up) | Stands up like a jeweller: magnifying glass on the spot, a diamond in it with the plus gleaming on top, one eyebrow raised. Every click brings him closer |
| Zoom out (the − pointer, or `Ctrl` and scroll down) | The glass flips over, the diamond shrinks, and so does he: a kitten, just as unimpressed. Every click makes him smaller |
| Volume | Sings when it goes up, shrinks when it goes down, folds his ears on mute |
| Nothing | After 1.5 s he picks something quiet at random: naps, loafs, sploots, kneads, looks around, washes or purrs. A new one follows every 5 to 25 s, now and then a yawn or a slow roll of the ball. After a minute and a half he mostly sleeps |

Text, link, resize, busy and not-allowed cursors keep their meaning as a small symbol at the click point.

## Updates

Every push to `main` that changes the app builds a new version on GitHub and publishes it as a release. Installed copies look for one at each start and once an hour, then download and install it without asking. If you are offline, the current version keeps working. Updates are signed; the app refuses anything not signed with the project's key.

One-time setup: add the private key as the repository secret `TAURI_SIGNING_PRIVATE_KEY` (Settings, Secrets and variables, Actions). Keep a backup. If the key is lost, installed copies can no longer be updated and need a fresh install.

## Work on it

Needs Node, Rust and the Visual Studio C++ build tools. The cat himself only needs the C# compiler that ships with Windows.

- `npm ci`, then `npm run dev` runs the app and `npm run build` makes the installer. For the update signature, set `TAURI_SIGNING_PRIVATE_KEY` to the key or its path first.
- `npm run demo` serves the same window at http://localhost:4747 with a live cat on the page. Add `?page=meet`, `?page=settings`, `?update=1` or `?update=fail` to see one screen.
- `build.ps1` builds only the cat, `bin\CatCursor.exe`, which also runs without the app.

| Path | Role |
|---|---|
| `src/CatRenderer.cs`, `src/Canvas.cs` | 3D skeleton, camera, drawing; the small, fast shape filler that keeps him light |
| `src/Brain.cs` | Poses, reactions, idle timing |
| `src/Style.cs` | Coats and every setting, saved in `%APPDATA%\CatCursor\settings.txt` |
| `src/Program.cs`, `src/Native.cs` | Overlay window, tray, pointer swap, mouse hook, volume |
| `src/Preview.cs`, `src/Demo.cs` | Animation clips and the localhost server |
| `web/` | The window: `index.html`, `app.css`, `app.js`. Characters are the `cats` list. `live.js` is for localhost only |
| `src-tauri/` | The Tauri app: window, updates, installer hooks. It starts the cat as a separate program and closes completely with its window |
| `.github/workflows/release.yml` | Builds, signs and publishes a version per push |

## Known limits

- While an administrator window is in front, Windows hides clicks and scrolling from him, so he only follows the pointer.
- Over the Start menu and search he becomes a still picture, because Windows draws those above every overlay.
- On the lock screen and UAC prompts you get the normal cursor.
- Zoom pointers are recognised by their picture, which Chrome, Edge, Firefox and every app built on them share. Programs with a different one, such as photo editors, keep theirs.
- Apps with a pointer of their own (Figma, the grabbing hand in browsers) keep it, and he stays beside it with every reaction. In a full-screen window with its own pointer, and when an app hides the pointer (games, video), he hides too.
