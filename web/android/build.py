# Builds the Android test app: python web/android/build.py out.apk [test.keystore]
# Needs (README.md has the details): npm install in this folder, Node 24, JDK 21, the Android SDK (ANDROID_HOME), and Python with numpy and pillow.
# The recordings go in only if they are in web/sound/music/ on this computer; they stay out of the repository, which is public.
import os, shutil, subprocess, sys, tempfile, time
HERE = os.path.dirname(os.path.abspath(__file__)); WEB = os.path.dirname(HERE); out = os.path.abspath(sys.argv[1]); win = os.name == 'nt'
run = lambda *a, cwd=HERE, **env: subprocess.run(a, cwd=cwd, check=True, env={**os.environ, **env})
at = lambda *p: os.path.join(HERE, *p); py = lambda f, *a: run(sys.executable, os.path.join(WEB, f), *a)
os.makedirs(at('www'), exist_ok=True)
with tempfile.TemporaryDirectory() as t:
    wide, full = os.path.join(t, 'wide.html'), os.path.join(t, 'full.html')
    py('pack.py'); py('wide.py', wide); py('sound/page.py', full, wide)
    py('android/page.py', at('www', 'index.html'), full, at('node_modules', 'three', 'build', 'three.min.js'), 'phone')
run('node', at('node_modules', '@capacitor', 'cli', 'bin', 'capacitor'), 'sync', 'android')
name = subprocess.run(['git', 'rev-parse', '--short', 'HEAD'], cwd=HERE, capture_output=True, text=True).stdout.strip() or 'test'
key = {'ACCRETION_KEY': os.path.abspath(sys.argv[2])} if len(sys.argv) > 2 else {}
run(at('android', 'gradlew.bat' if win else 'gradlew'), '--no-daemon', '-q', 'assembleDebug', cwd=at('android'), ACCRETION_BUILD=str(int(time.time() // 60)), ACCRETION_NAME=name, **key)
shutil.copy(at('android', 'app', 'build', 'outputs', 'apk', 'debug', 'app-debug.apk'), out); print(out, os.path.getsize(out))
