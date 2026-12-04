import subprocess
import json
from faster_whisper import WhisperModel

tmp = r'D:\04_tiktok_game\NICODROW\H0vQ5KugG-8\tmp_end.wav'
model = WhisperModel(r'D:\04_tiktok_game\NICODROW\work\models\large-v3-turbo', device='cpu', compute_type='int8')
segs, _ = model.transcribe(tmp, language='ja', beam_size=5)

out_file = r'D:\04_tiktok_game\NICODROW\H0vQ5KugG-8\ending_text.txt'
with open(out_file, 'w', encoding='utf-8') as f:
    for s in segs:
        t_start = 13200 + s.start
        t_end = 13200 + s.end
        h1, m1, s1 = int(t_start // 3600), int(t_start % 3600 // 60), int(t_start % 60)
        h2, m2, s2 = int(t_end // 3600), int(t_end % 3600 // 60), int(t_end % 60)
        line = f"[{h1:02d}:{m1:02d}:{s1:02d} - {h2:02d}:{m2:02d}:{s2:02d}] ({t_start:.1f}秒〜{t_end:.1f}秒) {s.text}\n"
        f.write(line)
        print(line, end='')

print("Finished!")
