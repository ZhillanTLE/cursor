# Cat cursor

A ginger lion-cat that replaces the Windows mouse pointer. Personal project, no dependencies, nothing to install.

## Use it

- **Start:** double-click `bin\CatCursor.exe`. A cat icon appears in the tray (check the `^` overflow).
- **Normal cursor on/off:** `Ctrl+Alt+Shift+C`, or the tray menu.
- **Pick a character, change how he moves:** open the app page (`demo.ps1`) and use the sidebar. Each character has a fixed look; the only one so far is Mumu (Mufasa). A running desktop cat picks changes up within a second.
- **Tray menu:** size, outline colour (presets, none or custom), click dot, start with Windows (off by default), quit.
- **Cursor ever stuck?** Run `bin\CatCursor.exe --restore`. Signing out also resets it: only in-memory cursors are changed, never your saved scheme.

The small dot is the exact click point.

| You do | He does |
|---|---|
| Move | Walks one paw at a time, in step with the distance; runs when you go fast |
| Left click | Pounces, with a ripple |
| Right click | Pounces with his other paw, with hearts |
| Middle click | Somersault |
| Drag | Clamps on and stretches |
| Scroll | Paddles his blue ball up or down |
| Volume | Sings when it goes up, shrinks when it goes down, folds his ears on mute |
| Nothing | After 1.5 s he picks something quiet at random: naps, loafs, sploots, kneads, looks around, washes or purrs. A new one follows every 5 to 25 s, now and then a yawn or a slow roll of the ball. After a minute and a half he mostly sleeps |

Text, link, resize, busy and not-allowed cursors keep their meaning as a small symbol at the click point.

## Work on it

- `build.ps1` builds the desktop app (quit the cat first).
- `demo.ps1` runs the app page at http://localhost:4747, using the same engine as the desktop app. Click a small cat to step through that animation frame by frame.

| File | Role |
|---|---|
| `src/CatRenderer.cs` | 3D skeleton, camera, drawing |
| `src/Style.cs` | Coats, eye colours and every setting. Characters themselves are the `cats` list in `web/index.html`. Saved in `%APPDATA%\CatCursor\settings.txt`. |
| `src/Canvas.cs` | Small, fast shape filler that keeps him light |
| `src/Brain.cs` | Poses, reactions, idle timing |
| `src/Program.cs`, `src/Native.cs` | Overlay window, tray, Windows cursor swap, mouse hook, volume |
| `web/index.html` | App page: one self-contained file, Poppins included |
| `src/Preview.cs`, `src/Demo.cs` | Animation clips and the local server for the app page |

## Known limits

- While an administrator window is in front, Windows hides clicks and scrolling from him, so he only follows the pointer.
- Over the Start menu and search he becomes a still picture, because Windows draws those above every overlay.
- On the lock screen and UAC prompts you get the normal cursor.
- Apps with their own custom cursor show that instead. He hides when an app hides the pointer (games, video).
