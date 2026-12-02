"""Original, bounded combo fanfares using the established PickDoll sound bank."""
from pathlib import Path
import runpy
import numpy as np

audio = runpy.run_path(str(Path(__file__).with_name('Generate-ArcadeAudio.py')))
write, rate, out = (audio[name] for name in ('write', 'RATE', 'OUT'))
def bell(frequency, duration, gain, pan):
    t = np.arange(int(rate * duration)) / rate
    phase = 2 * np.pi * frequency * t
    envelope = (1 - np.exp(-t * 220)) * np.exp(-t * 7) * np.minimum(1, (duration - t) / .045)
    signal = (np.sin(phase) + .10 * np.sin(2 * phase) + .025 * np.sin(3 * phase)) * envelope * gain
    return np.column_stack((signal * np.cos((pan + 1) * np.pi / 4), signal * np.sin((pan + 1) * np.pi / 4)))

clips = [audio['bank']['collect']]
for chain in range(2, 13):
    # Keep the approved two-combo timbre and prefix. Add exactly one note per step.
    phrase = [523.25, 659.25, 783.99, 1046.5, 1046.5, 1174.66, 1174.66,
              1318.51, 1318.51, 1567.98, 1567.98, 1760.0, 1760.0]
    melody = phrase[:chain + 1]
    beat = .125
    events = [(i * beat, frequency, .25, .48, (-1 if i % 2 else 1) * .08) for i, frequency in enumerate(melody)]
    finish = (len(melody) - 1) * beat
    for frequency, gain, pan in [(523.25,.055,-.12),(261.63,.04,0)]:
        # Keep the two-combo accompaniment in place; no low resolving chord at the new ending.
        events.append((2 * beat + .025, frequency, gain, .58, pan))
    clip = np.zeros((int(rate * (finish + .72)), 2))
    for time, frequency, gain, duration, pan in events:
        signal = bell(frequency, duration, gain, pan)
        start = int(time * rate)
        clip[start:start + len(signal)] += signal
    write(out / f'combo-{chain:02}.wav', clip, peak_level=.65)
    clips.append(clip)

# A spaced 1 → 2 → 4 → 8 → 12 comparison for listening; no player data.
preview = np.concatenate([np.concatenate((clips[chain - 1], np.zeros((int(rate * .4), 2)))) for chain in (2, 3, 4, 5, 8)])
preview_path = audio['ROOT'].parent / 'docs/android/media/week-16/combo-preview-rise.wav'
preview_path.parent.mkdir(parents=True, exist_ok=True)
write(preview_path, preview, peak_level=.65)
print('Generated additive combo 2-12 and preview:', preview_path)
