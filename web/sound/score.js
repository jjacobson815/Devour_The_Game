  // =========================================================================
  // THE SCORE: a sound of its own for each place, and lofi music under it that fills out as the hole grows.
  // Nothing is loaded. The instruments and noises are worked out once into short recordings (see BENCH), a small piece at a time, and then played like samples.
  // Everything with a pitch keeps to the chord the music is on, so a good run plays along with it.
  // It answers to the same calls as SoundEngine: setPlace, unlock, tick, tide, playSwallow, playTierUp, playAnchorSnap, playBileSquelch, playWin, cue.
  // =========================================================================
  const SCORE = {
    MUSIC: .34, EFFECTS: .52, AROUND: .2,    // How loud each of the three parts is
    AHEAD: .3,                               // Seconds of music written ahead of time
    TOGETHER: 12,                            // Never more swallows, notes and clicks of the hole than this at once
    // One entry per place. bars: the chords, lowest note first (that one is the bass). tune: what the melody plays over each bar, as
    // [eighth it falls on, which chord note counted from the bass, octaves up]. Drum lines are sixteenths, 0 to 9 for how hard.
    reef: { // inside a body: warm, close and muffled, on a heartbeat
      bpm: 70, swing: .16, muffle: 3400, room: [1.3, 1500, .5], keys: 'rhodes', lead: 'kalimba', bite: 'membrane',
      bars: [[38, 53, 57, 60, 64], [43, 53, 58, 62, 69], [36, 52, 58, 62, 69], [41, 52, 57, 60, 67], [46, 53, 57, 62, 65], [40, 55, 58, 62, 67], [45, 55, 58, 61, 65], [38, 53, 57, 60, 64]],
      tune: [[[2, 4, 1], [3, 3, 1], [5, 2, 1]], [[4, 4, 0], [7, 3, 1]], [[1, 4, 0], [3, 3, 1], [6, 2, 1]], [], [[2, 4, 1], [4, 3, 1], [5, 2, 1], [7, 1, 1]], [[3, 3, 1]], [[2, 4, 1], [3, 3, 1], [6, 2, 1]], []],
      kick: '9003000060020000', snare: '0000700000007002', hat: '4020502040205023'
    },
    deep: { // under a mile of water: slow, wide and glassy
      bpm: 60, swing: .1, muffle: 4600, room: [3.6, 3200, .7], keys: 'glass', lead: 'bell', bite: 'bubble',
      bars: [[44, 55, 60, 63, 70], [43, 58, 63, 67, 74], [41, 56, 60, 63, 67], [36, 55, 58, 63, 67], [44, 55, 60, 62, 67], [43, 53, 58, 62, 65], [41, 51, 56, 60, 67], [46, 56, 60, 63, 65]],
      tune: [[[2, 4, 1], [5, 3, 1]], [], [[1, 2, 1], [4, 4, 1]], [[6, 3, 1]], [[2, 3, 1], [3, 4, 1]], [], [[4, 4, 1], [7, 2, 1]], []],
      kick: '8000000005000000', snare: '0000000060000000', hat: '2000300020003010'
    },
    tide: { // on the coast at dusk: open, plucked, a little sunny
      bpm: 80, swing: .18, muffle: 7000, room: [1.9, 4200, .4], keys: 'rhodes', lead: 'nylon', bite: 'driftwood',
      bars: [[36, 52, 55, 59, 62], [47, 50, 57, 62, 66], [45, 52, 55, 60, 71], [38, 54, 60, 64, 71], [43, 54, 57, 59, 62], [40, 55, 59, 62, 66], [45, 52, 55, 60, 71], [38, 55, 60, 62, 64]],
      tune: [[[0, 4, 1], [3, 3, 1], [4, 2, 1], [6, 3, 1]], [[2, 2, 1], [5, 3, 0]], [[0, 3, 1], [3, 2, 1], [5, 1, 1]], [[4, 2, 1], [6, 3, 0]], [[1, 4, 1], [3, 3, 1], [6, 2, 1]], [[2, 4, 1], [4, 3, 1]], [[0, 3, 1], [3, 2, 1], [6, 1, 1]], []],
      kick: '9000002070000000', snare: '0000600000006000', hat: '5131513151315133'
    },
    orbit: { // high over the planet: tin and glass, unhurried
      bpm: 77.5, swing: .14, muffle: 5600, room: [2.4, 4200, .45], keys: 'rhodes', lead: 'bell', bite: 'tin',
      bars: [[43, 55, 59, 62, 66], [40, 55, 59, 62, 67], [48, 55, 59, 64, 67], [38, 54, 57, 62, 66]], tune: [[[2, 4, 1], [5, 3, 1]], [], [[1, 3, 1], [4, 2, 1]], [[6, 3, 1]]],
      kick: '9000000070000000', snare: '0000600000006000', hat: '4020402040204021'
    },
    star: { // among the kites: warm, plucked, a breeze
      bpm: 87, swing: .16, muffle: 7200, room: [1.7, 5000, .38], keys: 'rhodes', lead: 'nylon', bite: 'driftwood',
      bars: [[36, 52, 55, 60, 64], [41, 53, 57, 60, 64], [43, 55, 59, 62, 65], [36, 52, 55, 59, 64]], tune: [[[0, 3, 1], [3, 4, 1]], [[2, 2, 1], [5, 3, 1]], [[1, 4, 1], [4, 3, 1]], []],
      kick: '9000003070000000', snare: '0000600000006000', hat: '5131513151315131'
    },
    galaxy: { // the last place: slow and wide, and somewhere in it the first one
      bpm: 67.5, swing: .1, muffle: 4800, room: [4.2, 3400, .7], keys: 'glass', lead: 'kalimba', bite: 'bubble',
      bars: [[41, 53, 56, 60, 63], [37, 53, 56, 60, 65], [44, 55, 60, 63, 67], [39, 55, 58, 63, 65]], tune: [[[2, 4, 1], [5, 3, 1]], [], [[1, 2, 1], [4, 4, 1]], []],
      kick: '8000000005000000', snare: '0000000060000000', hat: '2000300020003010'
    }
  };

  // RECORDED MUSIC. A place that has an entry here plays that instead of the written tune (sound/page.py fills it in from sound/music/).
  // { layers: [{ from, vol, data }], loop: [start, end], scale }: a layer joins at size `from`, all of them run in step and loop between
  // the two times. scale: the notes that go with the recording, lowest first (MIDI), for everything the hole plays along with it.
  const TRACKS = {/*TRACKS*/};
  const REEL = { VOL: .8, OPEN: [5200, 8500, 14000, 19000], SLOW: .72, JOIN: 1.6 }; // OPEN: how much treble gets through at each size. SLOW: its speed while time is held. JOIN: seconds a layer takes to come in

  // ---- THE BENCH: every instrument and noise, worked out as plain numbers -------------------------------------------------------------
  // Each of them is made in pieces, so that the game never stands still for one: make() gives a generator that stops after every PIECE samples, says
  // how many seconds of recording that was, and gives the recording at the end. One may be left lying for another that is needed sooner: each has its own
  // place in the row of chance (START: how many throws come before it), so it comes out the same whenever and in whatever order it is made.
  const BENCH = (() => {
    const R = 44100, TAU = Math.PI * 2, hz = m => 440 * 2 ** ((m - 69) / 12), noise = () => rnd() * 2 - 1, PIECE = 2048; let rnd = createRng(4041);
    // The row of chance after n throws, without making them
    const after = n => { let s = 4041, a = 1664525, c = 1013904223; for (; n; n >>>= 1) { if (n & 1) s = Math.imul(s, a) + c >>> 0; c = Math.imul(c, a + 1); a = Math.imul(a, a); } return createRng(s); };
    const START = { membrane: [0, 26460, 52920, 79380, 123480, 167580, 211680, 295470, 379260], kick: [463050], heart: [481572], bass: [508032, 574182], kalimba: [640332, 706482, 772632], snare: [838782], rim: [868770], hat: [877590, 884646, 891702], shaker: [898758, 907578, 916398], dust: [925218], water: [2636554], rise: [3694954], snap: [3791974], crack: [3836074], sick: [3889038], whistle: [3919907], latch: [3968417], twang: [3994877], cork: [4030157],
      bubble: [4052207, 4067647, 4083087, 4098527, 4125001, 4151475, 4177949, 4230903, 4283857], driftwood: [4336811, 4350931, 4365051, 4379171, 4403442, 4427713, 4451984, 4549036, 4646088], nylon: [4743140, 4743343, 4743479, 4743571], tin: [4743633, 4759067, 4774501, 4789935, 4816395, 4842855, 4869315, 4922235, 4975155] }, ROOMS = 5028075;
    const each = function* (n, worth, fn) { for (let i = 0; i < n;) { const to = Math.min(n, i + PIECE), from = i; for (; i < to; i++) fn(i); yield (to - from) * worth; } };
    const wave = function* (sec, fn, chans = 1, R = 44100) { // fn gets the time in seconds, the sample and the channel
      const n = Math.floor(sec * R), b = new AudioBuffer({ length: n, numberOfChannels: chans, sampleRate: R });
      for (let c = 0; c < chans; c++) { const d = b.getChannelData(c), f = fn(c); yield* each(n, 1 / R, i => { d[i] = f(i / R, i); }); const tail = Math.min(n, 400); for (let i = 0; i < tail; i++) d[n - 1 - i] *= i / tail; }
      return b;
    };
    const level = function* (making, to) { const b = yield* making, chans = Array.from({ length: b.numberOfChannels }, (_, c) => b.getChannelData(c)); let m = 0; for (const d of chans) yield* each(d.length, 0, i => { m = Math.max(m, Math.abs(d[i])); }); for (const d of chans) yield* each(d.length, 0, i => { d[i] *= to / (m || 1); }); return b; };
    // A filter to run numbers through: low, band and high at once
    const sieve = () => { let l = 0, b = 0, at = -1, g = 0; return (x, f, q = .7) => { if (f !== at) { at = f; g = Math.min(1.2, 2 * Math.sin(Math.PI * Math.min(f, 9000) / R)); } const h = x - l - b / q; b += g * h; l += g * b; return { l, b, h }; }; };
    const fade = (t, up, down) => (t < up ? t / up : 1) * Math.exp(-Math.max(0, t - up) / down);

    // One bubble: it rings at the pitch its size gives it, and rises a little as it breaks
    const bubbles = list => { const st = list.map(q => ({ ...q, a: 0 })); return t => { let v = 0; for (const q of st) if (t >= q.at) { const u = t - q.at; q.a += TAU * q.f * (1 + q.rise * u / q.long) / R; v += Math.sin(q.a) * q.vol * Math.min(1, u / .0015) * Math.exp(-u / q.long); } return v; }; };

    return {
      // Begins a recording, or the room of a place at the rate of the sound card, and gives the way to its next piece
      begin(name, i) { const I = BENCH[name], chance = after(START[name] ? START[name][i] : 0); let run; return () => { rnd = chance; run = run || I.make(I.at ? I.at[i] : i); return run.next(); }; },
      room(key, rate) { const all = Object.keys(SCORE).filter(k => SCORE[k].room), [sec, dark] = SCORE[key].room, chance = after(all.slice(0, all.indexOf(key)).reduce((n, k) => n + 2 * Math.floor(SCORE[k].room[0] * rate), ROOMS)); let run; return () => { rnd = chance; run = run || BENCH.hollow(sec, dark, rate); return run.next(); }; },
      // -- instruments: [note they are worked out at], all played back a little higher or lower for the notes between
      rhodes: { at: [40, 47, 54, 61, 68, 75], make: m => { const f = hz(m), long = 2.6 * (50 / m); return level(wave(3.4, () => t => { const e = fade(t, .002, long), tine = Math.exp(-t / .11) * .55, y = Math.sin(TAU * f * t + (.6 + 1.7 * Math.exp(-t / .4)) * Math.sin(TAU * f * t) + tine * Math.sin(TAU * f * 14 * t)); return (Math.tanh(1.5 * y + .35) - .336) * e + .16 * Math.sin(TAU * f * 4 * t) * Math.exp(-t / .22); }), .8); } },
      glass: { at: [43, 52, 61, 70], make: m => { const f = hz(m); return level(wave(5, () => t => fade(t, .05, 1.7) * (Math.sin(TAU * f * t + .5 * Math.sin(TAU * f * 2.001 * t) * Math.exp(-t / .8)) + .22 * Math.sin(TAU * f * 3.003 * t) * Math.exp(-t / .7) + .5 * Math.sin(TAU * f * .9985 * t) + .07 * Math.sin(TAU * f * 5.02 * t) * Math.exp(-t / .3))), .8); } },
      kalimba: { at: [64, 72, 80], make: m => { const f = hz(m), k = sieve(); return level(wave(1.5, () => t => fade(t, .001, .42) * Math.sin(TAU * f * t) + .28 * Math.sin(TAU * f * 5.4 * t) * Math.exp(-t / .035) + .16 * Math.sin(TAU * f * 2 * t) * Math.exp(-t / .2) + k(noise(), 900, 1).b * .5 * Math.exp(-t / .008)), .8); } },
      bell: { at: [66, 75, 84], make: m => { const f = hz(m); return level(wave(4.2, () => t => fade(t, .003, 1.2) * Math.sin(TAU * f * t) + .5 * Math.sin(TAU * f * 1.002 * t) * fade(t, .01, 1.5) + .2 * Math.sin(TAU * f * 2.76 * t) * Math.exp(-t / .5) + .09 * Math.sin(TAU * f * 5.4 * t) * Math.exp(-t / .18)), .8); } },
      nylon: { at: [57, 64, 71, 78], make: m => { const f = hz(m), n = R / f, line = new Float32Array(Math.ceil(n) + 2); let v = 0; for (let i = 0; i < line.length; i++) line[i] = v += (noise() - v) * .42; const len = Math.ceil(n - .44), rest = n + .56 - len; let i = 0, last = 0, body = sieve(), low = 0;
        return level(wave(2.2, () => t => { const a = line[i % len], b = line[(i + 1) % len], x = b + (a - b) * rest; line[i % len] = (x * .56 + last * .44) * .9965; last = x; i++; low += (x - low) * .5; return low + body(x, 210, 2).b * .5; }), .8); } },
      bass: { at: [36, 43], make: m => { const f = hz(m), k = sieve(); return level(wave(1.5, () => t => fade(t, .006, .55) * (Math.sin(TAU * f * t) + .35 * Math.sin(TAU * f * 2 * t) * Math.exp(-t / .3) + .14 * Math.sin(TAU * f * 3 * t) * Math.exp(-t / .16)) + k(noise(), 500, 1).b * .25 * Math.exp(-t / .012)), .9); } },
      pad: { at: [50, 58, 66], make: m => { const f = hz(m), d = [.995, 1, 1.006]; return level(wave(7, c => t => { let v = 0; d.forEach((k, i) => { const p = TAU * f * k * t + i * 1.7 + c * (i - 1) * 1.6; v += Math.sin(p) + .3 * Math.sin(2 * p) + .1 * Math.sin(3 * p); }); return v * Math.sin(Math.PI * Math.min(1, t / 7)) ** 1.2; }, 2, 12000), .8); } },

      // -- drums, soft and dusty
      kick: { make: () => { let a = 0; const k = sieve(); return level(wave(.42, () => t => { a += TAU * (46 + 95 * Math.exp(-t / .028)) / R; return Math.tanh(1.6 * Math.sin(a) * fade(t, .002, .11)) + k(noise(), 1400, 1).l * .12 * Math.exp(-t / .006); }), .95); } },
      heart: { make: () => { let a = 0; const k = sieve(); return level(wave(.6, () => t => { a += TAU * (39 + 38 * Math.exp(-t / .05)) / R; return Math.sin(a) * fade(t, .012, .13) + .4 * Math.sin(2 * a) * fade(t, .01, .07) + k(noise(), 380, .8).l * .7 * fade(t, .01, .05); }), .95); } },
      snare: { make: () => { const k = sieve(), q = sieve(); return level(wave(.34, () => t => k(noise(), 1900, .8).b * fade(t, .002, .07) + q(noise(), 5200, .7).b * .3 * fade(t, .004, .1) + .55 * Math.sin(TAU * (185 - 60 * t) * t) * Math.exp(-t / .045)), .8); } },
      rim: { make: () => { const k = sieve(); return level(wave(.2, () => t => .8 * Math.sin(TAU * 820 * t) * Math.exp(-t / .013) + .5 * Math.sin(TAU * 1370 * t) * Math.exp(-t / .009) + k(noise(), 2600, 2).b * .5 * Math.exp(-t / .02)), .8); } },
      hat: { of: 3, make: i => { const k = sieve(); return level(wave(.16, () => t => k(noise(), 7600, .9).h * fade(t, .001, .018 + .01 * i)), .7); } },
      shaker: { of: 3, make: i => { const k = sieve(); return level(wave(.2, () => t => k(noise(), 5600, 1.6).b * fade(t, .02 + .008 * i, .032)), .7); } },
      dust: { make: () => { const s = [sieve(), sieve()], pop = [0, 0]; return level(wave(9.7, c => () => { if (rnd() < .00016) pop[c] = (.25 + rnd() ** 4) * (rnd() < .5 ? 1 : -1); const v = s[c](pop[c] * 5 + noise() * .012, 2300, .9); pop[c] *= .55; return v.b; }, 2), .8); } },

      // -- swallowing. size 0, 1, 2: a crumb, a mouthful, something huge. Each has a skin, a body and an air of its own
      membrane: { of: 9, make: i => { const z = Math.floor(i / 3), k = sieve(), q = sieve(), long = [.05, .085, .16][z], f = [430, 250, 128][z] * (1 + (i % 3) * .09); let a = 0;
        return level(wave([.3, .5, .95][z], () => t => { a += TAU * f * (1 - .45 * Math.exp(-t / (long * .35)) + .25 * Math.min(1, t / long)) / R; const throat = 300 + [1500, 1100, 700][z] * Math.exp(-(((t - long * .7) / (long * .5)) ** 2));
          return Math.sin(a) * fade(t, .004, long) + .35 * Math.sin(2 * a) * fade(t, .003, long * .5) + k(noise(), throat, 5).b * .6 * fade(t, .006, long * 1.1) + q(noise(), 2600, 1.2).b * .55 * Math.exp(-t / .006) + (z === 2 ? .8 * Math.sin(TAU * (58 - 14 * t) * t) * fade(t, .02, .22) : 0); }), .85); } },
      bubble: { of: 9, make: i => { const z = Math.floor(i / 3), n = [2, 4, 9][z], list = []; for (let j = 0; j < n; j++) { const f = [620, 400, 250][z] * (1 + rnd() * 1.6) * (j ? 1 : .8); list.push({ at: j ? rnd() * [.06, .13, .4][z] : 0, f, rise: .5 + rnd() * .7, long: 22 / f * (j ? 1 : 1.5), vol: j ? .3 + rnd() * .3 : 1 }); }
        const b = bubbles(list), k = sieve(); return level(wave([.35, .6, 1.2][z], () => t => b(t) + (z ? [0, .5, 1.1][z] * Math.sin(TAU * ([0, 92, 54][z] - 18 * t) * t) * fade(t, .012, [0, .1, .28][z]) : 0) + k(noise(), 900, .8).l * .1 * z * fade(t, .02, .1)), .85); } },
      driftwood: { of: 9, make: i => { const z = Math.floor(i / 3), f = [560, 330, 172][z] * (1 + (i % 3) * .11), k = sieve(), q = sieve(), drops = bubbles(Array.from({ length: [2, 4, 8][z] }, () => ({ at: .02 + rnd() * [.06, .14, .35][z], f: 900 + rnd() * 1500, rise: .8, long: .012 + rnd() * .012, vol: .1 + rnd() * .12 }))), d = [.03, .05, .1][z];
        return level(wave([.32, .55, 1.1][z], () => t => Math.sin(TAU * f * t) * fade(t, .001, d * 1.3) + .5 * Math.sin(TAU * f * 2.71 * t) * Math.exp(-t / (d * .6)) + .25 * Math.sin(TAU * f * 5.15 * t) * Math.exp(-t / (d * .3)) + drops(t) + k(noise(), [2600, 1900, 1300][z], .9).b * [.2, .32, .5][z] * fade(t, .012, d * 2) + (z === 2 ? q(noise(), 260, .8).l * .9 * fade(t, .03, .2) : 0)), .85); } },

      tin: { of: 9, make: i => { const z = Math.floor(i / 3), f = [1180, 640, 300][z] * (1 + (i % 3) * .13), k = sieve(), d = [.035, .07, .16][z];
        return level(wave([.35, .6, 1.2][z], () => t => Math.sin(TAU * f * t) * fade(t, .001, d) + .55 * Math.sin(TAU * f * 1.51 * t) * Math.exp(-t / (d * .8)) + .3 * Math.sin(TAU * f * 2.66 * t) * Math.exp(-t / (d * .5)) + k(noise(), [1500, 900, 480][z], 1).b * [.4, .6, .9][z] * fade(t, .008, d) + (z ? [0, .7, 1.2][z] * Math.sin(TAU * ([0, 110, 62][z] - 20 * t) * t) * fade(t, .01, [0, .09, .24][z]) : 0)), .85); } },

      // -- the rest of what happens
      whistle: { make: () => { let a = 0; const k = sieve(); return level(wave(1.1, () => t => { a += TAU * (560 + 760 * Math.exp(-t / .24) + 14 * Math.sin(TAU * 5.5 * t)) / R; return (Math.sin(a) + .12 * Math.sin(2 * a)) * fade(t, .035, .28) + k(noise(), 1500, 3).b * .18 * fade(t, .03, .2); }), .7); } },
      latch: { make: () => { const k = sieve(); return level(wave(.6, () => t => { const u = t - .055; let v = k(noise(), 3000, 1.4).b * .9 * Math.exp(-t / .005) + .5 * Math.sin(TAU * 880 * t) * Math.exp(-t / .012); if (u > 0) v += Math.sin(TAU * (150 - 90 * u) * u) * fade(u, .002, .09) + .4 * Math.sin(TAU * 1240 * u) * Math.exp(-u / .03); return v; }), .85); } },
      twang: { make: () => { let a = 0; const k = sieve(); return level(wave(.8, () => t => { a += TAU * (240 + 420 * Math.exp(-t / .035) + 12 * Math.sin(TAU * 21 * t) * Math.exp(-t / .2)) / R; return (Math.sin(a) + .5 * Math.sin(2 * a) + .25 * Math.sin(3 * a)) * fade(t, .001, .11) + k(noise(), 3400, 1).b * .9 * Math.exp(-t / .006); }), .85); } },
      cork: { make: () => { let a = 0; const k = sieve(); return level(wave(.5, () => t => { a += TAU * (260 + 520 * Math.min(1, t / .05)) / R; return Math.sin(a) * fade(t, .002, .035) + k(noise(), 1100, 3).b * .7 * Math.exp(-t / .02) + .5 * Math.sin(TAU * 95 * t) * fade(t, .004, .07); }), .85); } },
      sub: { make: () => { let a = 0; return level(wave(2.4, () => t => { a += TAU * (34 + 70 * Math.exp(-t / .22)) / R; return Math.tanh(1.7 * Math.sin(a)) * fade(t, .01, .62); }), .9); } },
      rise: { make: () => { const s = [sieve(), sieve()]; return level(wave(1.1, c => t => s[c](noise(), 300 + 4200 * (t / 1.1) ** 2, 1.6).b * (t / 1.1) ** 2.4 * (t > 1 ? (1.1 - t) * 10 : 1), 2), .6); } },
      snap: { make: () => { const k = sieve(); let a = 0; return level(wave(1, () => t => { a += TAU * (96 + 160 * Math.exp(-t / .06) + 9 * Math.sin(TAU * 17 * t) * Math.exp(-t / .3)) / R; return k(noise(), 2400, 1).b * 1.3 * Math.exp(-t / .011) + (Math.sin(a) + .5 * Math.sin(2.02 * a) + .25 * Math.sin(3.05 * a)) * .7 * fade(t, .002, .2); }), .85); } },
      crack: { make: () => { const list = Array.from({ length: 11 }, () => ({ at: rnd() ** 2 * .3, f: 1500 + rnd() * 3800, long: .04 + rnd() * .16, vol: .15 + rnd() * .3 })), k = sieve(); return level(wave(1.2, () => t => { let v = k(noise(), 3600, 1).b * .8 * Math.exp(-t / .012) + .9 * Math.sin(TAU * (120 - 40 * t) * t) * fade(t, .003, .13); for (const q of list) if (t > q.at) v += Math.sin(TAU * q.f * t) * q.vol * Math.exp(-(t - q.at) / q.long); return v; }), .8); } },
      sick: { make: () => { const k = sieve(); let a = 0; return level(wave(.7, () => t => { a += TAU * (118 - 70 * t + 16 * Math.sin(TAU * 23 * t)) / R; return k(Math.sin(a + 2.6 * Math.sin(a * 1.41)) + noise() * .25, 420 + 700 * Math.exp(-t / .1), 1.6).l * fade(t, .012, .17); }), .8); } },
      buoy: { make: () => level(wave(3.6, () => t => { let v = 0; for (const [k, g, d] of [[1, 1, 1.2], [2.02, .6, .8], [2.74, .55, .6], [4.1, .3, .3], [5.43, .2, .2]]) v += Math.sin(TAU * 294 * k * t) * g * Math.exp(-t / d); return v * Math.min(1, t / .002); }), .8) },
      whale: { make: () => { let a = 0; return level(wave(4.4, () => t => { const u = t / 4.4; a += TAU * (196 + 70 * Math.sin(Math.PI * u) - 50 * u + 3 * Math.sin(TAU * 4.6 * t)) / R; return (Math.sin(a) + .3 * Math.sin(2 * a) + .12 * Math.sin(3 * a)) * Math.sin(Math.PI * u) ** 1.6; }), .7); } },
      water: { make: () => level((function* () { const n = 11, s = [sieve(), sieve()], b = yield* wave(n + 1, c => t => s[c](noise(), 700, .7).l, 2); for (let c = 0; c < 2; c++) { const d = b.getChannelData(c), e = R; yield* each(e, 0, i => { d[i] = d[i] * Math.sqrt(i / e) + d[n * R + i] * Math.sqrt(1 - i / e); }); } b.loopTo = n; return b; })(), .8) },
      // (a room must be made at the rate the sound card runs at: another rate is refused)
      hollow: function* (sec, dark, rate) { const s = [sieve(), sieve()], b = yield* wave(sec, c => t => s[c](noise(), R / rate * dark * (.25 + .75 * Math.exp(-t / (sec * .3))), .7).l * Math.exp(-t / (sec * .23)) * Math.min(1, t / .012), 2, rate); let e = 0; const first = b.getChannelData(0); yield* each(first.length, 0, i => { e += first[i] * first[i]; }); for (let c = 0; c < 2; c++) { const d = b.getChannelData(c); yield* each(d.length, 0, i => { d[i] *= Math.sqrt(dark / 16000 / e); }); } return b; }
    };
  })();

  class Score {
    constructor() {
      this.ctx = null; this.asked = []; this.busy = []; this.waits = new Set(); this.muted = false; this.quiet = false; this.key = 'reef'; this.tier = 1; this.made = new Map(); this.step = 0; this.next = 0; this.chain = 0; this.dice = createRng(90210);
      // The recordings are made a few at a time while the page is idle, the first place's first
      this.todo = []; for (const k of ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy']) { const P = SCORE[k]; for (const n of [P.bite, 'kick', 'heart', P.keys, 'bass', P.lead, 'snare', 'rim', 'hat', 'shaker', 'dust', 'water', 'sub', 'rise', 'snap', 'crack', 'sick', 'pad', 'buoy', 'whale', 'whistle', 'latch', 'twang', 'cork']) for (let i = 0; i < this.count(n); i++) this.todo.push([n, i]); }
      this.wake(400);
    }
    // What was to be heard but still waits for its recording is not heard any more, once the hole is somewhere else, starts again, or the sound is turned off
    leave() { for (const v of this.waits) v.gone = true; this.waits.clear(); this.busy = this.busy.filter(v => !v.gone); for (const q of this.asked) q.t = Infinity; }
    get muted() { return this.off; }
    set muted(off) { this.off = off; if (off) this.leave(); }
    count(n) { const I = BENCH[n]; return I.at ? I.at.length : I.of || 1; }
    // Asks for a recording. then(recording, late) is called at once if it is there, otherwise as soon as it is made; what is to be heard at a time t goes before
    // what has none. late: how many seconds the first of those who waited for it was kept waiting. All of them move back by that, so they keep their distance
    need(k, begin, then, t = Infinity) {
      if (this.made.has(k)) return then(this.made.get(k), 0);
      let q = this.asked.find(q => q.k === k); if (!q) this.asked.push(q = { k, next: begin(), t, who: [] });
      q.t = Math.min(q.t, t); q.who.push(then); this.wake(0);
    }
    needs(n, i, then, t) { this.need(n + i, () => BENCH.begin(n, i), then, t); }
    // Notes that belong together, from the time t on: none begins before the recordings of all of them are there, and then all move back by the same time, so they keep their order and
    // their distance however few are ready. ask takes the place of needs() for each of them; ready() says that all have asked
    together(t) {
      const there = []; let left = 1, late = 0; const one = () => { if (!--left) for (const [then, b] of there) then(b, late); };
      return { ask: (n, i, then, at) => { left++; this.needs(n, i, b => { there.push([then, b]); if (left === 1) late = Math.max(0, this.ctx.currentTime - t); one(); }, at); }, ready: one };
    }
    wake(ms) { clearTimeout(this.timer); this.timer = setTimeout(() => this.work(), ms); }
    pick() { // what is to be heard now, then what else somebody waits for, then the rest
      const q = this.asked.find(q => q.t < Infinity) || this.asked.find(q => q.who.length) || this.asked[0]; if (q) return q;
      while (this.todo.length) { const [n, i] = this.todo.shift(); if (!this.made.has(n + i)) { const q = { k: n + i, next: BENCH.begin(n, i), t: Infinity, who: [] }; this.asked.push(q); return q; } }
      return null;
    }
    // One turn at the bench, and then the game has its turn: never more than a second of recording, and 8 thousandths of a second at most, or 20 while somebody waits or nobody plays yet
    work() {
      const t = performance.now(), hurry = () => !this.ctx || this.asked.some(q => q.who.length); let sec = 0, q;
      try {
        while (sec < .75 && performance.now() - t < (hurry() ? 20 : 8) && (q = this.pick())) {
          const r = q.next(); if (!r.done) { sec += r.value; continue; }
          this.asked.splice(this.asked.indexOf(q), 1); this.made.set(q.k, r.value); const late = q.t < Infinity ? Math.max(0, this.ctx.currentTime - q.t) : 0; for (const then of q.who) this.give(then, r.value, late);
        }
      } catch (e) { this.asked = this.asked.filter(o => o !== q); throw e; } finally { if (this.asked.length || this.todo.length) this.wake(hurry() ? 4 : 24); }
    }
    give(then, b, late) { then(b, late); }

    unlock() {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (!this.ctx && AC) {
        const c = this.ctx = new AC(), gain = (v, to) => { const g = c.createGain(); g.gain.value = v; if (to) g.connect(to); return g; };
        // everything ends in one soft limiter, so that nothing can clip however much happens at once
        const lim = c.createDynamicsCompressor(); lim.threshold.value = -9; lim.knee.value = 8; lim.ratio.value = 14; lim.attack.value = .003; lim.release.value = .18;
        const end = gain(.82, c.destination); lim.connect(end); this.all = gain(this.muted ? 0 : 1, lim);
        // music: through a worn tape (it wavers, it is rounded off, it has no treble), then ducked by what the hole does
        this.duck = gain(1, this.all); this.music = gain(this.quiet ? 0 : SCORE.MUSIC, this.duck);
        const wear = c.createWaveShaper(), x = new Float32Array(1025); for (let i = 0; i < 1025; i++) { const v = i / 512 - 1; x[i] = Math.tanh(1.5 * v) / Math.tanh(1.5); } wear.curve = x;
        const tape = c.createDelay(.1), tone = this.tone = c.createBiquadFilter(), thin = c.createBiquadFilter(); tape.delayTime.value = .012; tone.type = 'lowpass'; tone.Q.value = .5; tone.frequency.value = SCORE[this.key].muffle; thin.type = 'highpass'; thin.frequency.value = 38;
        for (const [f, d] of [[.47, .0011], [.13, .0016], [6.3, .00006]]) { const o = c.createOscillator(); o.frequency.value = f; o.connect(gain(d, tape.delayTime)); o.start(); }
        this.band = gain(1, tape); tape.connect(wear); wear.connect(tone); tone.connect(thin); thin.connect(this.music);
        this.soft = gain(1, this.band); // keys, pad and tune: the kick pushes these down a little
        // the space around it all
        this.hall = c.createConvolver(); this.hall.normalize = false; this.wet = gain(.5, this.all); this.hall.connect(this.wet); const lift = c.createBiquadFilter(); lift.type = 'highpass'; lift.frequency.value = 190; lift.connect(this.hall); this.send = gain(1, lift); // (no bass in the room: it only muddies)
        this.bandSend = gain(.22, this.send); this.soft.connect(this.bandSend);
        this.fx = gain(SCORE.EFFECTS, this.all); this.fx.connect(gain(.35, this.send));
        this.reelTone = c.createBiquadFilter(); this.reelTone.type = 'lowpass'; this.reelTone.Q.value = .4; this.reelTone.frequency.value = REEL.OPEN[0]; this.reelTone.connect(this.music);
        this.around = gain(0, this.duck); this.air = c.createBiquadFilter(); this.air.type = 'lowpass'; this.air.frequency.value = 300; this.air.connect(this.around); this.swellGain = gain(1, this.air);
        this.enter(true);
        document.addEventListener('visibilitychange', () => { if (document.hidden) c.suspend().catch(() => {}); else c.resume().catch(() => {}); });
      }
      if (this.ctx && this.ctx.state === 'suspended') this.ctx.resume().catch(() => {});
    }

    setPlace(L) { this.leave(); const key = Object.keys(LEVELS).find(k => LEVELS[k] === L); if (key === this.key && this.ctx) return; this.key = key; this.tier = 1; if (this.ctx) this.enter(false); }

    // Another place: its own room, air and band. The old tune is faded out first
    enter(first) {
      this.leave();
      const c = this.ctx, t = c.currentTime, P = this.P = SCORE[this.key], wet = P.room[2];
      const key = this.key; this.need('hall' + key, () => BENCH.room(key, c.sampleRate), b => { if (key === this.key) this.hall.buffer = b; }); this.wet.gain.setTargetAtTime(wet, t, .2);
      this.tone.frequency.setTargetAtTime(P.muffle, t, .3); this.step = 0; this.next = t + (first ? .15 : .9); this.chord = P.bars[0]; this.slow = 0;
      for (const o of this.loops || []) { o.gone = true; if (o.on) { o.g.gain.setTargetAtTime(0, t, .25); o.n.stop(t + 1.5); } }
      const loop = (name, vol, to, rate = 1) => { const n = c.createBufferSource(), g = c.createGain(), o = { n, g }; n.loop = true; n.playbackRate.value = rate; g.gain.value = 0; n.connect(g); g.connect(to);
        this.needs(name, 0, b => { if (o.gone) return; const t = c.currentTime; n.buffer = b; if (b.loopTo) n.loopEnd = b.loopTo; g.gain.setTargetAtTime(vol, t, .8); n.start(t); o.on = true; }); return o; };
      this.loops = [loop('dust', .24, this.music), loop('water', { reef: .5, deep: .75, tide: .55, orbit: .4, star: .4, galaxy: .6 }[this.key], this.swellGain, { reef: .7, deep: .5, tide: 1.5, orbit: .4, star: 1.2, galaxy: .35 }[this.key])];
      this.around.gain.setTargetAtTime(SCORE.AROUND, t, .6); this.air.frequency.setTargetAtTime({ reef: 260, deep: 210, tide: 1700, orbit: 240, star: 900, galaxy: 200 }[this.key], t, .4);
      this.swellGain.gain.cancelScheduledValues(t); this.swellGain.gain.setTargetAtTime(this.key === 'tide' ? .35 : 1, t, .3);
      this.band.gain.cancelScheduledValues(t); this.band.gain.setTargetAtTime(TRACKS[this.key] ? 0 : 1, t, .1); this.thread(first);
    }

    // The recorded music of this place, unpacked when you come to it. Until it is ready, or if it fails, the written tune plays
    async thread(first) {
      const c = this.ctx, key = this.key, T = TRACKS[key]; if (this.reel) { for (const q of this.reel) { q.g.gain.setTargetAtTime(0, c.currentTime, .35); q.n.stop(c.currentTime + 2.5); } this.reel = null; }
      if (!T) return;
      try {
        const all = await Promise.all(T.layers.map(q => c.decodeAudioData(Uint8Array.from(atob(q.data), x => x.charCodeAt(0)).buffer))); if (key !== this.key || this.reel) return;
        const at = c.currentTime + .1; this.reel = all.map((b, i) => { const n = c.createBufferSource(), g = c.createGain(); n.buffer = b; n.loop = true; [n.loopStart, n.loopEnd] = T.loop; g.gain.value = 0; n.connect(g); g.connect(this.reelTone); n.start(at, first ? 0 : T.loop[0]); return { n, g, from: T.layers[i].from || 1, vol: T.layers[i].vol || 1 }; });
        this.band.gain.setTargetAtTime(0, at, .2); this.chord = T.scale;
      } catch (e) { console.warn('The recording could not be read:', e.message); if (key === this.key) { delete TRACKS[key]; this.band.gain.setTargetAtTime(1, c.currentTime, .3); } }
    }

    // Plays one recording, or as soon as it is made if it isn't yet. note: which pitch, for instruments. far: how much of the room is heard
    play(name, t, vol, { note, i = 0, rate = 1, pan = 0, far = 0, to = this.fx, cut = 0, stop = 0, set = null } = {}) {
      const c = this.ctx, I = BENCH[name]; if (I.at && note !== undefined) { i = 0; I.at.forEach((m, k) => { if (Math.abs(m - note) < Math.abs(I.at[i] - note)) i = k; }); rate *= 2 ** ((note - I.at[i]) / 12); }
      const n = c.createBufferSource(), g = c.createGain(), v = { n, g, end: Infinity }; let last = g; n.playbackRate.value = rate; g.gain.value = vol; n.connect(g);
      if (cut) { const f = c.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = cut; g.connect(f); last = f; }
      if (pan && c.createStereoPanner) { const p = c.createStereoPanner(); p.pan.value = pan; last.connect(p); last = p; }
      last.connect(to); if (far) { const s = c.createGain(); s.gain.value = far; last.connect(s); s.connect(this.send); }
      const heard = (b, late) => {
        this.waits.delete(v); if (v.gone) return; const at = t + late, end = at + b.duration / rate; n.buffer = b; n.start(at); if (stop && at + stop < end) { g.gain.setValueAtTime(vol, at + stop); g.gain.setTargetAtTime(0, at + stop, .07); n.stop(at + stop + .5); }
        v.end = stop ? Math.min(end, at + stop + .3) : end;
      }; if (set) set.ask(name, i, heard, t); else this.needs(name, i, heard, t);
      if (v.end === Infinity) this.waits.add(v);
      return v;
    }

    // Called every step of the game: keeps the music written a little ahead
    tick(tier, slow = false) {
      if (!this.ctx) return;
      const t = this.ctx.currentTime; this.tier = tier; this.drag(slow);
      this.all.gain.setTargetAtTime(this.muted ? 0 : 1, t, .03); this.music.gain.setTargetAtTime(this.quiet ? 0 : SCORE.MUSIC, t, .08);
      if (this.reel) { for (const q of this.reel) { q.g.gain.setTargetAtTime(tier >= q.from ? q.vol * REEL.VOL : 0, t, REEL.JOIN / 3); q.n.playbackRate.setTargetAtTime(slow ? REEL.SLOW : 1, t, .3); } this.reelTone.frequency.setTargetAtTime(slow ? 900 : REEL.OPEN[tier - 1], t, .4); }
      if (this.next < t - .05) this.next = t + .05;
      if (this.tuned()) while (this.next < t + SCORE.AHEAD) this.write();
    }

    // The written tune waits until its instruments are made, so that no note of it comes late
    tuned() {
      const key = this.key, P = this.P; if (TRACKS[key] || this.ready === key) return true; if (this.tuning === key) return false; this.tuning = key; let left = 1; const one = () => { if (!--left && this.tuning === key) { this.ready = key; this.tuning = null; } };
      for (const n of [P.keys, 'bass', P.lead, 'heart', 'kick', 'rim', 'snare', 'hat', 'shaker', ...P === SCORE.deep ? ['pad'] : []]) for (let i = 0; i < this.count(n); i++) { left++; this.needs(n, i, one); } one(); return this.ready === key;
    }

    // One sixteenth of the music
    write() {
      const P = this.P, six = 60 / P.bpm / 4 * (this.slow ? 1.5 : 1), s = this.step % 16, bar = Math.floor(this.step / 16), n = bar % P.bars.length, turn = Math.floor(bar / P.bars.length), C = P.bars[n], r = this.dice, tier = this.tier;
      const t = this.next + (s % 4 === 2 ? P.swing * six : s % 2 ? P.swing * six * .5 : 0), late = t + r() * .012, hit = line => +P[line][s] / 9; this.next += six; this.step++;
      const T = TRACKS[this.key]; if (s === 0) this.chord = T ? T.scale : C;
      // keys: the chord on the one, rolled a little, and a quieter push later in the bar
      const strum = (at, vol, notes) => T || notes.forEach((m, i) => this.play(P.keys, at + i * (.012 + r() * .012), vol * (.8 + r() * .3), { note: m, pan: (i - 1.5) * .16, to: this.soft, stop: six * 15 }));
      if (s === 0) strum(late, .2, C.slice(1));
      if (s === 10 && P !== SCORE.deep && (n + turn) % 2 === 0) strum(late, .09, C.slice(2));
      if (s === 6 && P === SCORE.tide) strum(late, .07, C.slice(2, 4));
      if (!T) {
      if (s === 0 && (P === SCORE.deep || tier >= 3) && n % 2 === 0) for (const m of [C[1], C[3]]) this.play('pad', t, P === SCORE.deep ? .1 : .05, { note: m, to: this.soft });
      // the bass from the start in the heart's place, elsewhere from Size 2
      if (s === 0 || (s === 7 && n % 2 && P !== SCORE.deep) || (s === 10 && P !== SCORE.deep)) if (tier >= 2 || P === SCORE.reef) this.play('bass', late, s ? .17 : .25, { note: s === 7 ? C[0] + 7 : C[0], to: this.band, stop: six * (s ? 3 : 6) });
      // drums: a heartbeat or a soft kick, then the backbeat, then the hats
      const k = hit('kick'); if (k && (tier >= 2 || P === SCORE.reef)) { this.play(P === SCORE.reef && tier < 3 ? 'heart' : 'kick', t, .32 * k, { to: this.band }); const g = this.soft.gain; g.setTargetAtTime(1 - .3 * k, t, .008); g.setTargetAtTime(1, t + .07, .11); }
      const b = hit('snare'); if (b && tier >= 2) this.play(P === SCORE.reef || tier < 3 ? 'rim' : 'snare', t + .014, (P === SCORE.reef ? .3 : .42) * b, { to: this.band, pan: .08, far: .12 });
      const h = hit('hat'); if (h && (tier >= 3 || tier === 2 && s % 4 === 2)) this.play(P === SCORE.tide ? 'shaker' : 'hat', late, (P === SCORE.tide ? .3 : .26) * h * (.75 + r() * .4), { i: Math.floor(r() * 3), to: this.band, pan: -.22 });
      // the tune: from Size 2, resting every other time round until Size 4
      if (s % 2 === 0 && tier >= 2 && (tier === 4 || turn % 2 === 0 || n > 3)) for (const [at, i, up] of P.tune[n]) if (at * 2 === s) this.play(P.lead, late, .21 * (.8 + r() * .35), { note: C[i] + 12 * up, to: this.soft, far: .3, pan: .2 });
      }
      // and now and then something far away
      if (s === 4 && P === SCORE.deep && bar % 6 === 3) this.play('whale', t, .1, { rate: 2 ** ((this.chord[3] % 12 - 7) / 12) * .75, far: 1, to: this.air, pan: r() - .5 });
      if (s === 8 && P === SCORE.tide && bar % 7 === 4) this.play('buoy', t, .035, { rate: 2 ** (((this.chord[2] % 12) - 2) / 12), far: .5, pan: r() > .5 ? .6 : -.6 });
      if (P === SCORE.deep && s % 4 === 1 && r() < .1) this.play('bubble', t, .06, { i: Math.floor(r() * 3), rate: .7 + r() * .5, far: .6, pan: r() * 1.4 - .7 });
      if (P === SCORE.reef && (s === 0 || s === 3)) { const g = this.swellGain.gain; g.setTargetAtTime(s ? 1.15 : 1.5, t, .06); g.setTargetAtTime(.7, t + .18, .22); } // blood, on the beat
      if (P === SCORE.tide && s === 0 && bar % 2 === 0) { const g = this.swellGain.gain; g.setTargetAtTime(.75, t + .2, 1); g.setTargetAtTime(.22, t + 2.6, 1.1); } // a wave comes in and goes out
    }

    // Room for one more? The oldest small sound makes way
    room(end, weight = 0) {
      const t = this.ctx.currentTime; this.busy = this.busy.filter(v => v.end > t);
      if (this.busy.length < SCORE.TOGETHER) return true;
      const old = this.busy.find(v => v.weight <= weight); if (!old) return false; if (this.waits.delete(old)) old.gone = true; // (it was still waiting for its recording)
      old.g.gain.cancelScheduledValues(t); old.g.gain.setTargetAtTime(0, t, .012); this.busy.splice(this.busy.indexOf(old), 1); return true;
    }
    say(name, t, vol, more = {}, weight = 0) { if (!this.room(0, weight)) return; const v = this.play(name, t, vol, more); this.busy.push(Object.assign(v, { weight })); return v; }
    dip(to, hold, back) { const g = this.duck.gain, t = this.ctx.currentTime; g.cancelScheduledValues(t); g.setTargetAtTime(to, t, .03); g.setTargetAtTime(1, t + hold, back); }
    get on() { return Boolean(this.ctx) && !this.muted; }

    // A bite: the place's own swallow, by the size of the meal, and a note of the chord that climbs as bites follow each other
    playSwallow(tier, mass = 1.5) {
      if (!this.on) return;
      const t = this.ctx.currentTime, gap = t - (this.last || -9); if (gap < .035) { this.held = (this.held || 0) + mass; return; }
      mass += this.held || 0; this.held = 0; this.last = t; this.chain = gap < .7 ? this.chain + 1 : 0;
      const P = this.P, r = this.dice, z = mass < 3 ? 0 : mass < 14 ? 1 : 2, crowd = gap < .16 ? .62 : 1, pan = r() * .5 - .25;
      this.say(P.bite, t, [.5, .6, .72][z] * crowd, { i: z * 3 + Math.floor(r() * 3), rate: (.94 + r() * .12) * (z ? 1 : 1 + Math.min(6, this.chain) * .03), pan, far: [.1, .2, .35][z] }, z);
      const C = this.chord, k = this.chain % 8, m = C[1 + k % 4] + 12 * (Math.floor(k / 4) + (z === 2 ? 0 : 1));
      if (gap > .07) this.say(P.lead, t + .01, [.15, .2, .24][z] * crowd * (P === SCORE.deep ? .6 : 1), { note: m, pan: -pan, far: .35, stop: 1.1 }, 0);
      if (z === 2) { this.say(P.keys, t, .16, { note: C[1], far: .3 }, 1); this.dip(.75, .12, .2); }
      this.pile = (gap < .3 ? this.pile || 0 : 0) + mass; if (this.pile > 16 && z < 2) { this.pile = 0; this.say(P.bite, t + .03, .55, { i: 6 + Math.floor(r() * 3), rate: 1.12, far: .3 }, 2); } // a whole mouthful of small ones goes down as one
    }

    // Growing: the music draws back, a low drop, and the chord climbs in bells over it. The band comes back with one more player
    playTierUp() {
      if (!this.on) return;
      const t = this.ctx.currentTime, P = this.P, C = this.chord; this.dip(.3, .9, .5);
      this.say('sub', t, .62, {}, 9); this.say('rise', t, .16, { far: .5, rate: 1.5 }, 8);
      [C[1], C[2], C[3], C[4], C[1] + 12, C[3] + 12, C[4] + 12].forEach((m, i) => { this.say(P.lead, t + .06 + i * .085, .26 + i * .012, { note: m + 12, pan: (i % 2 ? 1 : -1) * .3, far: .6 }, 8); });
      for (const m of [C[0] + 12, C[2], C[4]]) this.say(P.keys, t + .04, .3, { note: m, far: .5 }, 8);
    }

    playAnchorSnap() {
      if (!this.on) return; const t = this.ctx.currentTime, C = this.chord; this.dip(.55, .25, .35);
      this.say(this.key === 'reef' ? 'snap' : this.key === 'deep' ? 'crack' : 'buoy', t, this.key === 'reef' || this.key === 'deep' ? .75 : .5, { far: .5 }, 7); this.say(this.P.bite, t + .05, .6, { i: 6, far: .3 }, 6);
      for (const [i, m] of [C[2], C[4]].entries()) this.say(this.P.lead, t + .12 + i * .11, .26, { note: m + 12, far: .6 }, 6);
    }

    playBileSquelch() { if (!this.on) return; this.dip(.7, .2, .3); this.say('sick', this.ctx.currentTime, .7, { far: .3 }, 5); }

    playWin() {
      if (!this.on) return; const t = this.ctx.currentTime, P = this.P, C = TRACKS[this.key] ? this.chord : P.bars[P === SCORE.tide ? 4 : 0]; this.dip(.12, 2.6, 1.2); this.say('sub', t, .85, { rate: .8 }, 9); this.say(P.bite, t, .85, { i: 7, rate: .7, far: .8 }, 9);
      [0, 1, 2, 3, 4].forEach(i => this.say(P.keys, t + .5 + i * .05, .32, { note: C[i] + (i ? 0 : 12), far: .8 }, 9)); [1, 2, 3, 4, 2, 4].forEach((i, k) => this.say(P.lead, t + .75 + k * .15, .28, { note: C[i] + (k > 3 ? 24 : 12), far: .8, pan: k % 2 ? .35 : -.35 }, 9));
    }

    // Power-ups and discoveries, by name
    cue(name) {
      if (!this.on) return; const t = this.ctx.currentTime, P = this.P, C = this.chord, run = (list, apart, vol, far = .6) => list.forEach((m, i) => this.say('bell', t + i * apart, vol, { note: m, far, pan: (i % 2 ? 1 : -1) * .35 }, 6));
      if (name === 'arrive') run([C[2] + 12, C[4] + 12, C[2] + 24], .13, .2);
      else if (name === 'lost') run([C[3] + 12, C[1] + 12], .2, .1);
      else if (name === 'surge') { this.dip(.35, 1.2, .8); this.say('sub', t, .9, { rate: .7 }, 9); this.say('rise', t, .4, { rate: .8, far: .6 }, 8); }
      else if (name === 'time') { const set = this.together(t); this.dip(.6, .4, .5); [C[4] + 24, C[3] + 24, C[2] + 24, C[1] + 24, C[4] + 12, C[3] + 12].forEach((m, i) => this.play('bell', t + i * .14, .17, { note: m, far: .9, pan: (i % 2 ? 1 : -1) * .35, set })); set.ready(); } // over the fanfare, which has all the seats: these six take none, so nothing makes way for them and they are never left out
      else if (name === 'horizon') { this.dip(.5, .5, .6); this.say('sub', t, .5, {}, 9); for (const m of C.slice(1)) this.say(P.keys, t + .03, .3, { note: m, far: .8 }, 8); run([C[1] + 12, C[3] + 12, C[1] + 24], .1, .16); }
      else if (name === 'over') run([C[3] + 12, C[2] + 12, C[1] + 12], .13, .1);
      else { this.dip(.6, .5, .5); run([C[1] + 12, C[2] + 12, C[3] + 12, C[4] + 12, C[1] + 24], .09, .22); } // found: a cyst, a half of the boss
    }
    // The three far places. whistle: a path is bent (k: the ships' size). latch: a dock comes off (k: which). cut: a string goes. pop: a pearl. host: the first place's own swallow, once more
    far(name, k = 0) {
      if (!this.on) return; const t = this.ctx.currentTime, C = this.chord;
      if (name === 'whistle') { this.say('whistle', t, .34, { rate: 1.25 - .11 * k, far: .5 }, 5); this.say(this.P.lead, t + .05, .16, { note: C[1 + k % 4] + 12, far: .5 }, 3); }
      else if (name === 'latch') { this.say('latch', t, .7, { rate: 1.12 - k * .025, far: .3, pan: k % 2 ? .3 : -.3 }, 6); this.say('bell', t + .02, .13, { note: C[1 + k % 4] + 12, far: .5 }, 4); }
      else if (name === 'cut') { this.dip(.7, .15, .3); this.say('twang', t, .7, { rate: 1.15 - .1 * k, far: .35 }, 6); for (let i = 0; i < 6; i++) this.say('driftwood', t + .09 + i * .062, .2, { i: i % 3, rate: 1.1 + i * .06, pan: (i % 2 ? 1 : -1) * .25, far: .2 }, 2); }
      else if (name === 'pop') { this.say('cork', t, .6, { rate: 1 + k * .12, far: .45 }, 6); this.say('kalimba', t + .04, .24, { note: C[2] + 12 + 12 * (k > 0), far: .6 }, 5); }
      else if (name === 'ball') { this.say('sub', t, .3, { rate: 1.3 }, 5); for (let i = 0; i < 16; i++) this.say('shaker', t + i * .034, .1 + .26 * Math.sin((i + 1) / 17 * Math.PI), { rate: .42 + i * .012, far: .5, pan: Math.sin(i * .8) * .5 }, 2); } // two shoals close up: a muffled rush
      else if (name === 'slap') { this.say('cork', t, .34, { rate: .55, far: .4 }, 4); for (let i = 0; i < 5; i++) this.say('shaker', t + .03 + i * .05, .2 - i * .03, { rate: .5, far: .4 }, 2); } // a hull goes over the bar
      else if (name === 'flutter') for (let i = 0, n = Math.round(k / .042); i < n; i++) this.say('shaker', t + i * .042, .34, { rate: 1.5 + .5 * i / n, far: .15 }, 2); // a sprinter's kick: it stops when the coasting begins (k: seconds)
      else if (name === 'host') this.say('membrane', t, .8, { i: 4, far: .5 }, 9);
      // the ending of the last place, step by step: a breath, two beats with nothing round them, the lap, the swallow, three specks
      else if (name === 'reveal') { this.dip(.55, 3.4, 1); this.say('rise', t + .4, .2, { rate: .5, far: .8 }, 6); this.say('sub', t + 2.6, .4, { rate: .7, far: .4 }, 7); }
      else if (name === 'breath') { this.dip(.12, 5, 1.2); this.say('whale', t + .3, .3, { rate: .5, far: .9 }, 8); }
      else if (name === 'beats') for (const at of [.35, 1.55]) this.say('heart', t + at, .95, { rate: .8, far: .3 }, 9);
      else if (name === 'lap') { this.say('cork', t, .4, { far: .6 }, 6); this.say('bell', t + .1, .2, { note: C[2] + 12, far: .8 }, 6); }
      else if (name === 'swallow') { this.dip(.3, 5, 1); this.say('rise', t + 2.2, .4, { rate: .4, far: .5 }, 8); this.say('sub', t + 3.4, .95, { rate: .55 }, 9); this.say('whale', t + 1, .25, { rate: .7, far: .9 }, 7); }
      else if (name === 'specks') { this.dip(.12, 6, 3); [2, 3, 4].forEach((i, k) => this.say('bell', t + .5 + k * .5, .16, { note: C[i] + 12, far: .9 }, 7)); }
    }

    // While time runs slow the band does too, as if the tape were being held
    drag(on) { if (Boolean(this.slow) === on) return; this.slow = on ? 1 : 0; this.tone.frequency.setTargetAtTime(on ? 650 : this.P.muffle, this.ctx.currentTime, .35); }

    // The Last Tide: water on the move
    tide(k) { if (this.ctx && this.key === 'tide') { const t = this.ctx.currentTime; if (Math.abs(k - (this.rushAt || 0)) > .02) { this.rushAt = k; this.air.frequency.setTargetAtTime(1500 + 2600 * k, t, .15); this.around.gain.setTargetAtTime(SCORE.AROUND * (1 + 1.4 * k), t, .15); } } }
  }
