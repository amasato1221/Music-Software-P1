# 素材ブラウザの「内蔵ループ」（Issue #176）を作るスクリプト。
# ドラムは内蔵ドラムの音（src/Modes/Sequencer/MusicSoftware.Sequencer/Assets/Drums、CC0）を並べ、
# ベース・コード・メロディ・効果音はこのスクリプトで合成する。どれも自作のため CC0 1.0 として配布する。
#
# 使い方: python3 tools/loops/make_loops.py [出力フォルダ]
#   出力フォルダを省くと src/MusicSoftware.App/Assets/Loops に書く（アプリのフォルダの Loops へコピーされる）。
#   必要なもの: Python 3 と numpy（ffmpeg は不要）。同じ入力からは毎回同じファイルができる（乱数の種を固定）。
#
# できるもの: 2小節（4/4拍子）のループ。44.1kHz・モノラル・16bit の WAV。
#   ファイル名は「区分_スタイル_キー_テンポbpm_loop.wav」（ドラム・効果音はキーなし）。
#   素材ブラウザはファイル名の「120bpm」からテンポを、「loop」からループだと読み取る。
#   ループの終わりからはみ出した余韻は先頭に重ねるので、くり返してもつなぎ目で途切れない。
import os, sys, wave
import numpy as np

SR = 44100
BARS = 2
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
DRUMS = os.path.join(REPO, "src", "Modes", "Sequencer", "MusicSoftware.Sequencer", "Assets", "Drums")
DEFAULT_OUT = os.path.join(REPO, "src", "MusicSoftware.App", "Assets", "Loops")
RNG = np.random.default_rng(176)

# ---------------------------------------------------------------- 共通の部品

def t(seconds):
    return np.arange(int(seconds * SR)) / SR

def midi_freq(note):
    return 440.0 * 2 ** ((note - 69) / 12)

def onepole_lp(x, cutoff):
    """1次のローパス。cutoff は数値か、x と同じ長さの配列（時間で変わる）。"""
    c = np.broadcast_to(np.asarray(cutoff, dtype=np.float64), x.shape)
    a = np.exp(-2 * np.pi * c / SR)
    y = np.empty_like(x); s = 0.0
    for i in range(len(x)):
        s = (1 - a[i]) * x[i] + a[i] * s; y[i] = s
    return y

def onepole_hp(x, cutoff):
    return x - onepole_lp(x, cutoff)

def adsr(n, attack, decay, sustain, release_at, release):
    """n サンプルの包絡。release_at（秒）から release（秒）で 0 へ。"""
    tt = np.arange(n) / SR
    e = np.where(tt < attack, tt / max(attack, 1e-6),
                 sustain + (1 - sustain) * np.exp(-(tt - attack) / max(decay, 1e-6)))
    rel = tt >= release_at
    level = np.interp(release_at, tt, e) if n > 0 else 0
    e[rel] = level * np.exp(-(tt[rel] - release_at) / max(release, 1e-6))
    return e

def saw(freq, n, phase=0.0):
    ph = (phase + freq * np.arange(n) / SR) % 1.0
    return 2 * ph - 1

def square(freq, n, width=0.5):
    ph = (freq * np.arange(n) / SR) % 1.0
    return np.where(ph < width, 1.0, -1.0)

def sine(freq, n):
    return np.sin(2 * np.pi * freq * np.arange(n) / SR)

def read_wav(path):
    with wave.open(path, "rb") as w:
        rate, ch, width = w.getframerate(), w.getnchannels(), w.getsampwidth()
        raw = w.readframes(w.getnframes())
    assert width == 2, path
    x = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768
    x = x.reshape(-1, ch).mean(axis=1)
    if rate != SR:  # 内蔵ドラムは 48kHz なので 44.1kHz へ直線補間で変換する
        n = int(len(x) * SR / rate)
        x = np.interp(np.arange(n) * rate / SR, np.arange(len(x)), x)
    return x

class Loop:
    """2小節のループの入れ物。はみ出した余韻は先頭に重ねて書き出す。"""

    def __init__(self, bpm):
        self.bpm = bpm
        self.beat = 60.0 / bpm
        self.n = int(round(BARS * 4 * self.beat * SR))
        self.buf = np.zeros(self.n * 2)

    def at(self, beats):
        return int(round(beats * self.beat * SR))

    def add(self, signal, beats, gain=1.0):
        s = self.at(beats)
        e = min(len(self.buf), s + len(signal))
        self.buf[s:e] += gain * signal[: e - s]

    def finish(self, rms_db=-16.0, peak_db=-1.0):
        """音量をそろえる（平均の大きさ rms_db を目安に、いちばん大きいところが peak_db を超えない範囲で）。"""
        x = self.buf[: self.n].copy()
        x += self.buf[self.n: 2 * self.n]  # 余韻を先頭へ（つなぎ目で途切れない）
        x -= np.mean(x)
        peak = np.max(np.abs(x))
        rms = np.sqrt(np.mean(x ** 2))
        if peak <= 0:
            return x
        return x * min(10 ** (peak_db / 20) / peak, 10 ** (rms_db / 20) / rms)

def write(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(pcm.tobytes())

# ---------------------------------------------------------------- 音色

def bass_voice(note, seconds, kind):
    n = int(seconds * SR) + int(0.25 * SR)
    f = midi_freq(note)
    if kind == "sub":
        x = sine(f, n) + 0.25 * sine(2 * f, n)
        env = adsr(n, 0.004, 0.25, 0.7, seconds, 0.04)
        return x * env
    if kind == "pluck":
        x = saw(f, n) + 0.5 * sine(f / 2, n)
        cutoff = 300 + 2200 * np.exp(-np.arange(n) / SR / 0.08)
        return onepole_lp(onepole_lp(x, cutoff), cutoff) * adsr(n, 0.002, 0.18, 0.35, seconds, 0.05)
    # "saw"：太いのこぎり波のベース
    x = saw(f, n) + saw(f * 1.006, n, 0.3) + 0.6 * square(f / 2, n)
    cutoff = 500 + 900 * np.exp(-np.arange(n) / SR / 0.12)
    return onepole_lp(onepole_lp(x, cutoff), 1800) * adsr(n, 0.003, 0.2, 0.6, seconds, 0.05) * 0.5

def pad_voice(note, seconds):
    n = int(seconds * SR) + int(0.6 * SR)
    f = midi_freq(note)
    x = sum(saw(f * d, n, p) for d, p in ((1.0, 0.0), (1.005, 0.33), (0.995, 0.66)))
    return onepole_lp(onepole_lp(x, 2200), 3000) * adsr(n, 0.12, 0.8, 0.75, seconds, 0.35) * 0.3

def keys_voice(note, seconds):
    """エレピ風（倍音ごとに減衰の速さを変える）。"""
    n = int(seconds * SR) + int(0.5 * SR)
    f = midi_freq(note)
    tt = np.arange(n) / SR
    x = sum(a * np.sin(2 * np.pi * f * k * tt) * np.exp(-tt / d)
            for k, a, d in ((1, 1.0, 1.2), (2, 0.45, 0.5), (3, 0.2, 0.25), (4, 0.12, 0.12), (7, 0.05, 0.05)))
    rel = tt >= seconds
    x[rel] *= np.exp(-(tt[rel] - seconds) / 0.12)
    return x * np.minimum(1, tt / 0.003)

def pluck_voice(note, seconds, brightness=0.5):
    """カープラス・ストロングの弦をはじいた音。"""
    n = int(seconds * SR) + int(0.4 * SR)
    period = max(2, int(round(SR / midi_freq(note))))
    buf = RNG.uniform(-1, 1, period)
    out = np.empty(n)
    keep = 0.5 + 0.49 * brightness
    for i in range(n):
        j = i % period
        out[i] = buf[j]
        buf[j] = keep * buf[j] + (1 - keep) * buf[(j + 1) % period]
        buf[j] *= 0.996
    tt = np.arange(n) / SR
    rel = tt >= seconds
    out[rel] *= np.exp(-(tt[rel] - seconds) / 0.08)
    return out

def lead_voice(note, seconds):
    n = int(seconds * SR) + int(0.2 * SR)
    f = midi_freq(note)
    tt = np.arange(n) / SR
    vib = 1 + 0.004 * np.sin(2 * np.pi * 5.5 * tt) * np.minimum(1, tt / 0.3)
    ph = np.cumsum(f * vib) / SR % 1.0
    x = np.where(ph < 0.5, 1.0, -1.0) + 0.5 * (2 * ph - 1)
    return onepole_lp(x, 2800) * adsr(n, 0.01, 0.3, 0.7, seconds, 0.08) * 0.4

def bell_voice(note, seconds):
    n = int(seconds * SR) + int(0.8 * SR)
    f = midi_freq(note)
    tt = np.arange(n) / SR
    mod = np.sin(2 * np.pi * f * 3.5 * tt) * 2.0 * np.exp(-tt / 0.4)
    return np.sin(2 * np.pi * f * tt + mod) * np.exp(-tt / 0.7) * np.minimum(1, tt / 0.002)

VOICES = {"pad": pad_voice, "keys": keys_voice, "pluck": pluck_voice, "lead": lead_voice, "bell": bell_voice}

# ---------------------------------------------------------------- コード進行

NOTE = {"C": 0, "C#": 1, "D": 2, "Eb": 3, "E": 4, "F": 5, "F#": 6, "G": 7, "Ab": 8, "A": 9, "Bb": 10, "B": 11}

def chord_notes(name, octave=4):
    """「Am」「F」「G7」「Cmaj7」などを MIDI 番号の和音（低い順）にする。"""
    root = name[:2] if len(name) > 1 and name[1] in "#b" else name[:1]
    quality = name[len(root):]
    base = 12 * (octave + 1) + NOTE[root]
    shapes = {"": (0, 4, 7), "m": (0, 3, 7), "7": (0, 4, 7, 10), "m7": (0, 3, 7, 10), "maj7": (0, 4, 7, 11), "sus4": (0, 5, 7)}
    return [base + i for i in shapes[quality]], base

# ---------------------------------------------------------------- ドラム

def load_kit(kit):
    folder = os.path.join(DRUMS, kit)
    return {os.path.splitext(f)[0]: read_wav(os.path.join(folder, f)) for f in sorted(os.listdir(folder)) if f.endswith(".wav")}

# 16分音符ごとの並び（2小節＝32）。x＝強く、o＝弱く、.＝なし
DRUM_PATTERNS = {
    "ポップ": ("standard", 120, {
        "kick":         "x.......x.x.....x.......x.x.....",
        "snare":        "....x.......x.......x.......x...",
        "hihat_closed": "x.o.x.o.x.o.x.o.x.o.x.o.x.o.x.o."}),
    "ロック": ("standard", 128, {
        "kick":         "x.....x.x.......x.....x.x.......",
        "snare":        "....x.......x.......x.......x...",
        "hihat_closed": "x.x.x.x.x.x.x.x.x.x.x.x.x.x.x.x.",
        "crash":        "x..............................."}),
    "ヒップホップ": ("standard", 90, {
        "kick":         "x.........x..x..x.......x.x.....",
        "snare":        "....x.......x.......x.......x..o",
        "hihat_closed": "x.x.x.x.x.x.x.x.x.x.x.x.x.xxx.x.",
        "hihat_open":   "..............x..............x.."}),
    "ファンク": ("standard", 100, {
        "kick":         "x..x..x...x.....x..x..x...x..x..",
        "snare":        "....x..o.o..x.......x..o.o..x...",
        "hihat_closed": "xoxoxoxoxoxoxoxoxoxoxoxoxoxoxoxo"}),
    "ハウス": ("electro", 128, {
        "kick":         "x...x...x...x...x...x...x...x...",
        "clap":         "....x.......x.......x.......x...",
        "hihat_closed": "x.o.x.o.x.o.x.o.x.o.x.o.x.o.x.o.",
        "hihat_open":   "..x...x...x...x...x...x...x...x."}),
    "エレクトロ": ("electro", 120, {
        "kick":         "x.....x...x.....x.....x...x..x..",
        "snare":        "....x.......x.......x.......x...",
        "hihat_closed": "x.xxx.x.x.xxx.x.x.xxx.x.x.xxx.x.",
        "cowbell":      "......o.......o.......o.......o."}),
    "ハーフタイム": ("electro", 90, {
        "kick":         "x.........x.....x......x..x.....",
        "snare":        "........x...............x.......",
        "hihat_closed": "x.x.x.x.x.x.x.x.x.x.x.x.x.x.x.x."}),
    "シャッフル": ("standard", 100, {  # 3連の跳ねは下の swing で付ける
        "kick":         "x.......x.x.....x.......x.....x.",
        "snare":        "....x.......x.......x.......x...",
        "ride":         "x.ox.ox.ox.ox.ox.ox.ox.ox.ox.ox."}),
}

FILLS = {  # 2つめ（B）は2小節目の最後の拍をフィルにする
    "standard": {"snare": "............................xoxx", "tom_high": "........................x.......", "tom_mid": ".........................x......", "tom_low": "..........................x....."},
    "electro": {"snare": "........................x.x.xxxx", "tom_low": "............................x..."},
}

def drum_loop(style, variation, kits):
    kit_name, bpm, pattern = DRUM_PATTERNS[style]
    kit = kits[kit_name]
    loop = Loop(bpm)
    rows = dict(pattern)
    if variation == "B":
        for sound, steps in FILLS[kit_name].items():
            base = rows.get(sound, "." * 32)
            rows[sound] = "".join(f if f != "." else (b if i < 24 else ".") for i, (b, f) in enumerate(zip(base, steps)))
        rows["kick"] = rows["kick"][:28] + "...."
        if "crash" not in rows:
            rows["crash"] = "x" + "." * 31
    swing = 0.33 if style == "シャッフル" else (0.08 if style in ("ヒップホップ", "ファンク") else 0.0)
    for sound, steps in rows.items():
        for i, c in enumerate(steps):
            if c == ".":
                continue
            beat = i / 4 + (swing / 4 if i % 2 == 1 else 0)
            loop.add(kit[sound], beat, 1.0 if c == "x" else 0.45)
    return loop.finish()

# ---------------------------------------------------------------- 音階の楽器

def bass_loop(key, bpm, chords, kind, rhythm):
    """rhythm は1拍目からの (拍, 長さ, 和音の音から何番目か(0=根音, 8=1オクターブ上)) の並び（1小節分。和音ごとにくり返す）。"""
    loop = Loop(bpm)
    beats_per_chord = 8 / len(chords)
    for ci, name in enumerate(chords):
        _, root = chord_notes(name, octave=2)
        start = ci * beats_per_chord
        for b, length, step in rhythm:
            if b >= beats_per_chord:
                continue
            note = root + (12 if step == 8 else (7 if step == 5 else 0))
            loop.add(bass_voice(note, length * loop.beat, kind), start + b, 0.9)
    return loop.finish()

def chord_loop(bpm, chords, voice, rhythm, octave=4):
    loop = Loop(bpm)
    beats_per_chord = 8 / len(chords)
    for ci, name in enumerate(chords):
        notes, _ = chord_notes(name, octave)
        start = ci * beats_per_chord
        for b, length in rhythm(beats_per_chord):
            for k, note in enumerate(notes):
                loop.add(VOICES[voice](note, length * loop.beat), start + b + k * (0.02 if voice == "keys" else 0.0), 0.5)
    return loop.finish()

def arp_loop(bpm, chords, voice, order, step=0.5, octave=4):
    loop = Loop(bpm)
    beats_per_chord = 8 / len(chords)
    for ci, name in enumerate(chords):
        notes, _ = chord_notes(name, octave)
        tones = notes + [notes[0] + 12]
        steps = int(beats_per_chord / step)
        for s in range(steps):
            note = tones[order[s % len(order)] % len(tones)]
            loop.add(VOICES[voice](note, step * loop.beat * 0.9), ci * beats_per_chord + s * step, 0.6)
    return loop.finish()

def melody_loop(bpm, voice, notes):
    """notes は (拍, 長さ, MIDI 番号) の並び（2小節分）。"""
    loop = Loop(bpm)
    for b, length, note in notes:
        loop.add(VOICES[voice](note, length * loop.beat), b, 0.6)
    return loop.finish()

def straight(beats_per_chord):  # 和音を伸ばす
    return [(0, beats_per_chord)]

def pulses(beats_per_chord):  # 8分の刻み
    return [(i * 0.5, 0.4) for i in range(int(beats_per_chord * 2))]

def offbeat(beats_per_chord):  # 裏拍
    return [(i + 0.5, 0.35) for i in range(int(beats_per_chord))]

def comp(beats_per_chord):  # 歯切れのよい伴奏
    pattern = [(0, 0.75), (1.5, 0.4), (2.5, 0.4), (3.5, 0.4)]
    return [p for p in pattern if p[0] < beats_per_chord]

# ---------------------------------------------------------------- 効果音

def fx_loop(name, bpm, kits):
    loop = Loop(bpm)
    n = loop.n
    tt = np.arange(n) / SR
    if name == "上昇":
        progress = tt / tt[-1]
        noise = RNG.uniform(-1, 1, n)
        x = onepole_lp(noise, 300 + 9000 * progress ** 2) * (0.2 + 0.8 * progress)
        x += 0.3 * np.sin(2 * np.pi * np.cumsum(200 + 800 * progress ** 2) / SR) * progress
        loop.buf[:n] += x
        loop.buf[n:] = 0  # 上昇は先頭へ重ねない（最後で切れて次の小節の頭へ入る作り）
        return loop.finish()
    if name == "下降":
        progress = tt / tt[-1]
        noise = RNG.uniform(-1, 1, n)
        x = onepole_lp(noise, 9000 * (1 - progress) ** 2 + 200) * (1 - progress) ** 1.5
        x += 0.4 * np.sin(2 * np.pi * np.cumsum(900 * (1 - progress) + 60) / SR) * (1 - progress)
        loop.buf[:n] += x
        loop.buf[n:] = 0
        return loop.finish()
    if name == "シェイカー":
        for i in range(32):
            m = int(0.09 * SR)
            burst = onepole_hp(RNG.uniform(-1, 1, m), 5000) * np.exp(-np.arange(m) / SR / (0.03 if i % 2 else 0.05))
            loop.add(burst, i / 4 + (0.04 if i % 2 else 0), 1.0 if i % 4 == 2 else 0.55)
        return loop.finish()
    # 「パーカッション」：カウベル・タムの合いの手
    kit = kits["electro"]
    for i, c in enumerate("x..o..x...o.x...x..o..x...o.x.o."):
        if c != ".":
            loop.add(kit["cowbell"] if c == "x" else kit["tom_high"], i / 4, 0.8 if c == "x" else 0.6)
    return loop.finish()

# ---------------------------------------------------------------- 一覧（48個）

POP = ["C", "G", "Am", "F"]          # 王道の進行（C）
SAD = ["Am", "F", "C", "G"]          # 小室風（Am）
DARK = ["Em", "C", "D", "Bm"]        # Em
WARM = ["Fmaj7", "Em7", "Dm7", "Cmaj7"]  # ゆったり（C）
HOUSE = ["Gm7", "Ebmaj7"]            # Gm（ハウス）
FUNK = ["Dm7", "G7"]                 # Dm（ファンク）

def jobs():
    kits = {"standard": load_kit("standard"), "electro": load_kit("electro")}
    out = []
    # ドラム 16（8スタイル × A/B）
    for style, (_, bpm, _) in DRUM_PATTERNS.items():
        for v in ("A", "B"):
            out.append(("drums", f"ドラム_{style}{v}_{bpm}bpm_loop.wav", lambda s=style, v=v: drum_loop(s, v, kits)))
    # ベース 10
    eighths = [(i * 0.5, 0.45, 0) for i in range(8)]
    octave_jump = [(0, 0.45, 0), (0.5, 0.45, 8), (1, 0.45, 0), (1.5, 0.45, 8), (2, 0.45, 0), (2.5, 0.45, 8), (3, 0.45, 0), (3.5, 0.45, 8)]
    roots = [(0, 1.8, 0), (2, 1.8, 0)]
    offbeat_bass = [(0.5, 0.4, 0), (1.5, 0.4, 0), (2.5, 0.4, 0), (3.5, 0.4, 0)]
    funk_bass = [(0, 0.3, 0), (0.75, 0.2, 8), (1.5, 0.3, 0), (2, 0.25, 5), (2.75, 0.2, 0), (3.5, 0.3, 8)]
    hiphop_bass = [(0, 1.4, 0), (1.75, 0.5, 0), (2.5, 1.2, 5)]
    bass = [
        ("ベース_ポップ_C_120bpm_loop.wav", "C", 120, POP, "pluck", eighths),
        ("ベース_オクターブ_C_120bpm_loop.wav", "C", 120, POP, "saw", octave_jump),
        ("ベース_ロック_Am_128bpm_loop.wav", "Am", 128, SAD, "saw", eighths),
        ("ベース_サブ_Am_90bpm_loop.wav", "Am", 90, SAD, "sub", hiphop_bass),
        ("ベース_ハウス_Gm_128bpm_loop.wav", "Gm", 128, HOUSE, "saw", offbeat_bass),
        ("ベース_ファンク_Dm_100bpm_loop.wav", "Dm", 100, FUNK, "pluck", funk_bass),
        ("ベース_ゆったり_C_90bpm_loop.wav", "C", 90, WARM, "sub", roots),
        ("ベース_エレクトロ_Em_120bpm_loop.wav", "Em", 120, DARK, "saw", octave_jump),
        ("ベース_ヒップホップ_Em_90bpm_loop.wav", "Em", 90, DARK, "sub", hiphop_bass),
        ("ベース_ポップ_Am_100bpm_loop.wav", "Am", 100, SAD, "pluck", eighths),
    ]
    for name, key, bpm, chords, kind, rhythm in bass:
        out.append(("bass", name, lambda k=key, b=bpm, c=chords, kd=kind, r=rhythm: bass_loop(k, b, c, kd, r)))
    # コード 10
    chords = [
        ("コード_パッド_C_120bpm_loop.wav", 120, POP, "pad", straight, 4),
        ("コード_ピアノ_C_120bpm_loop.wav", 120, POP, "keys", comp, 4),
        ("コード_刻み_Am_128bpm_loop.wav", 128, SAD, "keys", pulses, 4),
        ("コード_パッド_Am_90bpm_loop.wav", 90, SAD, "pad", straight, 3),
        ("コード_ハウス_Gm_128bpm_loop.wav", 128, HOUSE, "keys", offbeat, 4),
        ("コード_ファンク_Dm_100bpm_loop.wav", 100, FUNK, "pluck", comp, 4),
        ("コード_エレピ_C_90bpm_loop.wav", 90, WARM, "keys", straight, 4),
        ("コード_パッド_Em_100bpm_loop.wav", 100, DARK, "pad", straight, 3),
        ("コード_ギター風_Em_120bpm_loop.wav", 120, DARK, "pluck", pulses, 3),
        ("コード_ベル_C_100bpm_loop.wav", 100, WARM, "bell", offbeat, 5),
    ]
    for name, bpm, prog, voice, rhythm, octave in chords:
        out.append(("chords", name, lambda b=bpm, p=prog, v=voice, r=rhythm, o=octave: chord_loop(b, p, v, r, o)))
    # メロディ・アルペジオ 8
    up = [0, 1, 2, 3]
    updown = [0, 1, 2, 3, 2, 1]
    broken = [0, 2, 1, 3]
    C5 = 72
    pop_melody = [(0, 1, C5 + 4), (1, 0.5, C5 + 2), (1.5, 0.5, C5), (2, 1, C5 + 2), (3, 1, C5 + 7),
                  (4, 1, C5 + 9), (5, 0.5, C5 + 7), (5.5, 0.5, C5 + 4), (6, 2, C5 + 5)]
    A4 = 69
    sad_melody = [(0, 1.5, A4 + 3), (1.5, 0.5, A4 + 2), (2, 1, A4), (3, 1, A4 + 7),
                  (4, 1.5, A4 + 8), (5.5, 0.5, A4 + 7), (6, 1, A4 + 3), (7, 1, A4 + 2)]
    melodies = [
        ("melody", "メロディ_アルペジオ_C_120bpm_loop.wav", lambda: arp_loop(120, POP, "pluck", up, 0.25, 4)),
        ("melody", "メロディ_アルペジオ_Am_128bpm_loop.wav", lambda: arp_loop(128, SAD, "pluck", updown, 0.25, 4)),
        ("melody", "メロディ_ベル_C_100bpm_loop.wav", lambda: arp_loop(100, WARM, "bell", broken, 0.5, 5)),
        ("melody", "メロディ_シンセ_Gm_128bpm_loop.wav", lambda: arp_loop(128, HOUSE, "lead", [0, 2, 3, 1], 0.5, 4)),
        ("melody", "メロディ_リード_C_120bpm_loop.wav", lambda: melody_loop(120, "lead", pop_melody)),
        ("melody", "メロディ_ピアノ_Am_90bpm_loop.wav", lambda: melody_loop(90, "keys", sad_melody)),
        ("melody", "メロディ_プラック_Em_100bpm_loop.wav", lambda: arp_loop(100, DARK, "pluck", broken, 0.5, 4)),
        ("melody", "メロディ_ベル_Dm_100bpm_loop.wav", lambda: arp_loop(100, FUNK, "bell", updown, 0.5, 5)),
    ]
    out.extend(melodies)
    # 効果音・パーカッション 4
    for name, bpm in (("上昇", 120), ("下降", 120), ("シェイカー", 100), ("パーカッション", 128)):
        out.append(("fx", f"効果音_{name}_{bpm}bpm_loop.wav", lambda n=name, b=bpm: fx_loop(n, b, kits)))
    return out

def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_OUT
    items = jobs()
    assert len(items) == 48, len(items)
    for folder, name, make in items:
        path = os.path.join(out_dir, folder, name)
        write(path, make())
        print(path)

if __name__ == "__main__":
    main()
