# Cuts a recording so that it can go round without a seam: python loop.py in.wav out.m4a start end
# It plays from its beginning once, then between the two times. The last moment before `end` is blended into what leads up to `start`.
import subprocess, sys
import numpy as np
src, out, start, end = sys.argv[1], sys.argv[2], float(sys.argv[3]), float(sys.argv[4])
R = 44100
raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', src, '-f', 'f32le', '-ac', '2', '-ar', str(R), '-'], capture_output=True, check=True).stdout
x = np.frombuffer(raw, 'f4').reshape(-1, 2).copy()
a, b, n = round(start * R), round(end * R), round(.06 * R)
# move the end by up to 12 ms to where the two waves line up best
lead = x[a - n:a].sum(1); shifts = range(-530, 531); b += max(shifts, key=lambda k: float((x[b + k - n:b + k].sum(1) * lead).sum()))
k = np.linspace(0, 1, n)[:, None]
x[b - n:b] = x[b - n:b] * np.cos(k * np.pi / 2) ** 2 + x[a - n:a] * np.sin(k * np.pi / 2) ** 2
y = np.concatenate([x[:b], x[a:a + R // 2]]) # a little more than is played, so that the coder has something to run on into
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ac', '2', '-ar', str(R), '-i', '-', '-c:a', 'aac', '-b:a', '128k', '-movflags', '+faststart', out], input=y.astype('f4').tobytes(), check=True)
print(out, 'loop', [round(a / R, 5), round(b / R, 5)])
