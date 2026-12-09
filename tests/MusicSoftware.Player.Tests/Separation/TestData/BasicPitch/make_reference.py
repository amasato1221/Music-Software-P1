import sys, json, numpy as np
sys.path.insert(0, '/tmp/bp/x')
from basic_pitch import note_creation as nc
from basic_pitch.constants import AUDIO_N_SAMPLES, FFT_HOP, AUDIO_SAMPLE_RATE
import onnxruntime as ort
from basic_pitch.inference import unwrap_output

def tone(sr, f, dur, amp=0.3):
    t = np.arange(int(sr*dur))/sr
    env = np.exp(-t*2.0)
    y = sum(amp/(h) * np.sin(2*np.pi*f*h*t) for h in range(1,6))
    return (y*env).astype(np.float32)

sr = AUDIO_SAMPLE_RATE
def midi_hz(m): return 440*2**((m-69)/12)
y = np.zeros(int(sr*6.0), np.float32)
events = [(0.5, 60, 0.8), (1.5, 64, 0.8), (2.5, 67, 0.8), (3.5, 48, 1.5), (3.5, 72, 1.5)]
for st, m, d in events:
    s = int(st*sr); x = tone(sr, midi_hz(m), d); y[s:s+len(x)] += x
np.asarray(y, '<f4').tofile('/tmp/bpref/input_22050.f32')

sess = ort.InferenceSession('/tmp/bp/x/basic_pitch/saved_models/icassp_2022/nmp.onnx')
nol = 30; olen = nol*FFT_HOP; hop = AUDIO_N_SAMPLES - olen
orig = len(y)
a = np.concatenate([np.zeros(olen//2, np.float32), y])
wins = []
for i in range(0, a.shape[0], hop):
    w = a[i:i+AUDIO_N_SAMPLES]
    if len(w) < AUDIO_N_SAMPLES: w = np.pad(w, (0, AUDIO_N_SAMPLES-len(w)))
    wins.append(w)
X = np.stack(wins)[:, :, None]
outs = {'note':[], 'onset':[], 'contour':[]}
for k in range(X.shape[0]):
    r = sess.run(["StatefulPartitionedCall:1","StatefulPartitionedCall:2","StatefulPartitionedCall:0"], {"serving_default_input_2:0": X[k:k+1]})
    for name, v in zip(['note','onset','contour'], r): outs[name].append(v)
u = {k: unwrap_output(np.concatenate(v), orig, nol) for k,v in outs.items()}
print('windows', X.shape[0], 'frames', u['note'].shape)
u['note'].astype('<f4').tofile('/tmp/bpref/note.f32'); u['onset'].astype('<f4').tofile('/tmp/bpref/onset.f32')
_, ev = nc.model_output_to_notes(u, onset_thresh=0.5, frame_thresh=0.3, min_note_len=11, include_pitch_bends=False, melodia_trick=True)
ev = sorted(ev, key=lambda e:(e[0], e[2]))
for e in ev: print(round(float(e[0]),4), round(float(e[1]),4), e[2], round(float(e[3]),4))
json.dump([[float(e[0]), float(e[1]), int(e[2]), float(e[3])] for e in ev], open('/tmp/bpref/notes.json','w'))
