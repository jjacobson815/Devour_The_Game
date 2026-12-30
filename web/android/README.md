# Accretion on Android: the test app

The web game inside a small Android app ([Capacitor](https://capacitorjs.com)), for trying it on a real phone. It isn't in any store, and `test.accretion.game` is not the final app id: a store never lets that change, so it waits for the game's name.

- `page.py` writes three.js into the finished page, so that the game needs no internet. `build.py` does everything: page, music, app.
- `android/app/src/main/java/.../MainActivity.java` is the only code of our own: full screen, screen stays on, Back pauses the game and leaves it only from the title screen, and the page starts again if Android stops it.
- `www/` and the copy in the app are made by the build. Never edit them.

## Build it

Needs Node 24, JDK 21, Python with numpy and pillow, and the Android SDK in `ANDROID_HOME` (platform 37, build tools 36).

```
cd web/android && npm install
python build.py accretion-test.apk test.keystore
```

The key and the recordings stay out of this public repository. Without the recordings in `web/sound/music/` the app plays the written tunes. Without the key the computer's own debug key signs the app, and a phone then has to remove the old one first, which also forgets your place.

Tests: `node web/tests/all.cjs app picture saving` covers the title screen, the pause and the volume, a lost picture and the page without internet, and the saved progress. Nothing automatic covers the app itself.
