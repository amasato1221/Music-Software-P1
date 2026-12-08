# 内蔵ドラム音（スタンダード／エレクトロ）を作るスクリプト。
# スタンダード: Karoryfer Samples「Big Rusty Drums」「Swirly Drums」（CC0-1.0）から1音ずつ切り出す。
# エレクトロとクラップ: このスクリプトで合成する（自作のため CC0 として配布）。
# 使い方: python3 make_drums.py <big-rusty-drums のフォルダ> <swirly-drums のフォルダ> <出力フォルダ>
import subprocess, sys, os, wave
import numpy as np

SR = 48000
RNG = np.random.default_rng(1234)

def decode(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)

def finish(x, seconds, fade=0.05, peak_db=-1.0):
    n = min(len(x), int(seconds * SR))
    x = x[:n].copy()
    # 先頭の無音を少しだけ詰める（打った瞬間から鳴るように）
    thr = np.max(np.abs(x)) * 0.02
    start = int(np.argmax(np.abs(x) > thr))
    start = max(0, start - int(0.001 * SR))
    x = x[start:]
    f = min(len(x), int(fade * SR))
    if f > 0:
        x[-f:] *= np.linspace(1, 0, f) ** 2
    x *= 10 ** (peak_db / 20) / max(1e-9, np.max(np.abs(x)))
    return x

def write(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())

def t(seconds):
    return np.arange(int(seconds * SR)) / SR

def env(seconds, decay):
    return np.exp(-t(seconds) / decay)

def noise(seconds):
    return RNG.uniform(-1, 1, int(seconds * SR))

def onepole_hp(x, cutoff):
    a = np.exp(-2 * np.pi * cutoff / SR)
    y = np.zeros_like(x); prev_x = 0.0; prev_y = 0.0
    for i, v in enumerate(x):
        prev_y = a * (prev_y + v - prev_x); prev_x = v; y[i] = prev_y
    return y

def onepole_lp(x, cutoff):
    a = np.exp(-2 * np.pi * cutoff / SR)
    y = np.zeros_like(x); s = 0.0
    for i, v in enumerate(x):
        s = (1 - a) * v + a * s; y[i] = s
    return y

def sweep(seconds, f0, f1, k):
    tt = t(seconds)
    freq = f1 + (f0 - f1) * np.exp(-tt / k)
    return np.sin(2 * np.pi * np.cumsum(freq) / SR)

def clap():
    x = np.zeros(int(0.45 * SR))
    for i, d in enumerate([0, 0.011, 0.022, 0.034]):
        n = noise(0.45 - d) * env(0.45 - d, 0.006 if i < 3 else 0.09)
        s = int(d * SR); x[s:] += n[:len(x) - s]
    return onepole_lp(onepole_hp(x, 900), 6000)

def metallic(seconds, decay, cutoff):
    freqs = [205.3, 304.4, 369.6, 522.7, 540.0, 800.0]
    x = sum(np.sign(np.sin(2 * np.pi * f * t(seconds))) for f in freqs)
    return onepole_hp(x, cutoff) * env(seconds, decay)

def electro():
    kick = sweep(1.0, 160, 48, 0.035) * env(1.0, 0.32)
    kick[: int(0.004 * SR)] += onepole_lp(noise(0.004), 3000) * 0.15
    snare = 0.6 * sweep(0.35, 260, 180, 0.03) * env(0.35, 0.06) + onepole_hp(noise(0.35), 1500) * env(0.35, 0.09)
    rim = onepole_hp(np.sin(2 * np.pi * 1700 * t(0.08)) + noise(0.08) * 0.3, 800) * env(0.08, 0.008)
    hh_closed = metallic(0.12, 0.022, 7000)
    hh_pedal = metallic(0.15, 0.03, 6000)
    hh_open = metallic(0.9, 0.25, 7000)
    def tom(f):
        return sweep(0.7, f * 1.6, f, 0.08) * env(0.7, 0.2)
    crash = onepole_hp(noise(2.2) + 0.5 * metallic(2.2, 10, 3000), 3500) * env(2.2, 0.6)
    ride = onepole_hp(metallic(1.6, 0.6, 2500) + 0.3 * noise(1.6), 3000) * env(1.6, 0.5)
    cow_t = t(0.4)
    cow = onepole_lp(np.sign(np.sin(2 * np.pi * 540 * cow_t)) + np.sign(np.sin(2 * np.pi * 800 * cow_t)), 2500) * env(0.4, 0.08)
    return {
        "kick": (kick, 1.0), "sidestick": (rim, 0.08), "snare": (snare, 0.35), "clap": (clap(), 0.45),
        "hihat_closed": (hh_closed, 0.12), "hihat_pedal": (hh_pedal, 0.15), "hihat_open": (hh_open, 0.9),
        "tom_low": (tom(80), 0.7), "tom_mid": (tom(120), 0.7), "tom_high": (tom(170), 0.7),
        "crash": (crash, 2.2), "ride": (ride, 1.6), "cowbell": (cow, 0.4),
    }

def standard(rusty, swirly):
    S = lambda p: decode(os.path.join(rusty, "Samples", p))
    kick = S("kick_24/kick/kick/k_vl12_rr1.flac") + 0.35 * S("kick_24/kick/oh/k_vl12_rr1.flac")
    snare = S("snare_14/center/top/sn_center_vl9_rr1.flac") + 0.6 * S("snare_14/center/oh/sn_center_vl9_rr1.flac")
    return {
        "kick": (kick, 0.8), "sidestick": (S("snare_14/sidestick/top/sn_ss_vl4_rr1.flac"), 0.4),
        "snare": (snare, 0.7), "clap": (clap(), 0.45),
        "hihat_closed": (S("hihat_14/tc/cl/ht_tc_vl7_rr1.flac"), 0.35),
        "hihat_pedal": (S("hihat_14/chik/cl/ht_chik_vl4_rr1.flac"), 0.35),
        "hihat_open": (S("hihat_14/open/cl/ht_open_vl5_rr1.flac"), 1.6),
        "tom_low": (S("tom_18/center/cl/t18_vl7_rr1.flac"), 1.2),
        "tom_mid": (S("tom_15/center/cl/t15_vl6_rr1.flac"), 1.0),
        "tom_high": (S("tom_14/center/cl/t14_vl5_rr1.flac"), 0.9),
        "crash": (S("crash_17/cr/oh/cr_vl4_rr1.flac"), 3.0),
        "ride": (S("ride_22/rd/cl/rd_vl8_rr1.flac"), 2.0),
        "cowbell": (decode(os.path.join(swirly, "Samples/cowbell/cowbell_vl8_rr1.wav")), 0.5),
    }

def main():
    rusty, swirly, out = sys.argv[1:4]
    for kit, sounds in (("standard", standard(rusty, swirly)), ("electro", electro())):
        for name, (x, sec) in sounds.items():
            fade = 0.3 if sec > 1.5 else min(0.05, sec / 4)
            write(os.path.join(out, kit, name + ".wav"), finish(x, sec, fade=fade))

main()
