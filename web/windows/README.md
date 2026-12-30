# Accretion on Windows: started, on hold

Parked on 2026-12-29 before it was finished. **It has never been run or built.** It stands on `claude/app-title`, which has the title screen, pause and volume it needs.

- `main.js` is the program round the web game (Electron): one window, full screen (F11 or Alt+Enter), no internet, saves in small files in the user's own folder.
- `preload.js` gives the page `accretionApp` (Quit, full screen) and `accretionDisk` (saving).

Still to do: `icon.png`, `package.json`, a `build.py` like `web/android/build.py` (without `phone` for `page.py`, since `preload.js` says it is an app) that packs a Windows x64 zip with `@electron/packager` 20.3.1 and Electron 45.8.3, and a test run of the program. Without a paid signature Windows warns at the first start.
