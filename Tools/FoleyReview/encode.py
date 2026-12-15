"""Render the annotated team review from the Unity player capture."""
import os
import re
import subprocess as sp
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

os.chdir(Path(__file__).resolve().parents[2] / "Builds/FoleyReview")
FPS, W, H = 24, 1280, 720
N = 40 * FPS
log = Path("review.log").read_text(errors="replace")
if f"FINISHED {N}" not in log or "AUDIO True Stereo 48000" not in log or "Exception:" in log:
    raise RuntimeError("Revisar review.log. No hay una captura completa de Unity con audio.")
events = [(int(n), k) for n, k in re.findall(r"^SOUND (\d+) (\S+)", log, re.M) if int(n) < N]
clips = set(k for _, k in events)
expected = set("""01_vida_C 02_bloqueo 03_ultimo_escudo 04_quemadura_A 04_quemadura_B
09_canon_automatico 10_canon_impacto_v2
12_cohete_salida 13_cohete_impacto 15_mortero_salida 16_mortero_impacto_v2
18_cuchilla_barrido 19_cuchilla_impacto_v2 21_lanzallamas_inicio 22_lanzallamas_loop
25_municion_baja_v2 26_pickup_v2 dash_manual_wazel habilidad_lista_manual_wazel overheat_100_manual_wazel""".split())
if any("_dron_" in k for k in clips):
    raise RuntimeError("Se detectó audio de ataque del dron")
if expected - clips:
    raise RuntimeError(f"Faltan sonidos en la toma: {sorted(expected-clips)}")
mix = np.fromfile("mix.f32", np.float32)
if mix.size != 2 * 48000 * N // FPS or not np.isfinite(mix).all():
    raise RuntimeError("Duración o muestras de audio incorrectas")
peak = float(np.abs(mix).max())
gain = 0.85 / peak
levels = np.abs(mix.reshape(N, -1)).max(axis=1) * gain
for n, k in events:
    if k in expected and levels[n:n+8].max() < .001:
        raise RuntimeError("Silencio en " + k)
print(f"Unity: {len(expected)} clips verificados. Ganancia global x{gain:.2f}", flush=True)
# Each section introduces the action just before the first transient.
cuts = [
 (0, "PRUEBA DE SONIDO", "DUMPSTER FIRE", "20 efectos en juego   /   Sin música"),
 (47, "ARMAS", "Cañón automático", "Disparo e impacto"),
 (90, "ARMAS", "Munición baja", "Aviso al llegar al 10 %"),
 (115, "ARMAS", "Lanzacohetes", "Salida del cohete y explosión"),
 (197, "ARMAS", "Mortero", "Lanzamiento e impacto"),
 (275, "ARMAS", "Cuchilla giratoria", "Barrido y contacto"),
 (361, "ARMAS", "Lanzallamas", "Encendido y fuego continuo"),
 (479, "ENEMIGOS", "Dron", "Ataque sin sonido"),
 (570, "JUGADOR", "Escudo", "Golpe bloqueado"),
 (609, "JUGADOR", "Último escudo", "Rotura"),
 (651, "JUGADOR", "Daño directo", "Pérdida de vida"),
 (691, "JUGADOR", "Dash", "Impulso hacia adelante"),
 (720, "JUGADOR", "Pickup", "Recogida de objeto"),
 (747, "JUGADOR", "Habilidad lista", "Aviso de disponibilidad"),
 (780, "OVERHEAT", "Alarma al 100 %", "Inicio del evento"),
 (877, "OVERHEAT", "Quemadura", "Daño por calor   /   Variante A"),
 (925, "OVERHEAT", "Quemadura", "Daño por calor   /   Variante B"),
]
def font(name, size):
    return ImageFont.truetype("C:/Windows/Fonts/"+name+".ttf", size)
label, head, body, small = font("consolab",20), font("impact",54), font("bahnschrift",26), font("consolab",17)
white = (255,250,237)
accent = (255,166,49)
black = (15,16,19)
lut = [int(min(255, (v/255)**.88*265)) for v in range(256)]*3
shade = Image.new("L", (1,200))
shade.putdata([round(230*(x/199)**.93) for x in range(200)])
shade = shade.resize((W,200))
base = Image.new("RGB",shade.size, (8,10,13))
# Pre-render the titles so the source is only decoded once.
def title(j):
    _, cat, name, detail = cuts[j]
    layer = Image.new("RGBA", (W,175))
    d = ImageDraw.Draw(layer)
    d.rectangle((44,39,49,137),fill=accent)
    d.text((69,39), name, font=head, fill=white,anchor="lt")
    d.text((70,115), detail, font=body, fill=white,anchor="lt")
    d.text((1234,134), f"{j+1:02} / {len(cuts)}", font=label,fill=white,anchor="rb")
    return layer
titles = [title(j) for j in range(len(cuts))]
def frame(i):
    j = max(k for k,c in enumerate(cuts) if c[0]<=i)
    start, cat, *_ = cuts[j]
    with Image.open(f"frames/{i:04}.jpg") as src:
        im = src.convert("RGB").point(lut)
    im.paste(base,(0,H-200),shade)
    im.paste(titles[j],(0,540+int(12*max(0,1-(i-start)/6)**2)),titles[j])
    d = ImageDraw.Draw(im)
    x = 254 + int(label.getlength(cat))
    d.polygon([(44,36),(x+14,36),(x,77),(44,77)],fill=black)
    d.polygon([(44,36),(226,36),(212,77),(44,77)],fill=accent)
    d.text((59,56),"DUMPSTER FIRE",font=label,fill=black,anchor="lm")
    d.text((237,56),cat,font=label,fill=white,anchor="lm")
    d.text((1236,56),f"00:{i//FPS:02}  /  00:40",font=small,anchor="rm",fill=white,stroke_width=2,stroke_fill=black)
    # Scrolling waveform of the rendered stereo mix.
    for index in range(41):
        k=i+index-20
        v=levels[k] if 0<=k<N else 0
        h=1+round(26*float(v)**.55)
        left=991+index*6
        d.rectangle((left,609-h,left+2,609+h),fill=accent if index<=20 else (152,152,149))
    d.rectangle((1111,577,1113,641),fill=white)
    d.rectangle((0,H-6,W,H),fill=(56,55,54))
    d.rectangle((0,H-6,round((i+1)*W/N),H),fill=accent)
    for n,*_ in cuts[1:]:
        x=round(n*W/N)
        d.rectangle((x,H-6,x+2,H),fill=black)
    if i>=N-7:
        im=Image.blend(im,Image.new("RGB",im.size), (i-(N-8))/7)
    return im

out = Path("DumpsterFire_SFX.mp4")
temp = out.with_suffix(".partial.mp4")
command = ["ffmpeg","-y","-loglevel","error","-f","rawvideo","-pix_fmt","rgb24","-s","1280x720","-r",str(FPS),"-i","pipe:0",
           "-f","f32le","-ar","48000","-ac","2","-i","mix.f32","-map","0:v","-map","1:a","-c:v","libx264","-preset","veryfast",
           "-crf","19","-pix_fmt","yuv420p","-c:a","aac","-b:a","224k","-af",f"volume={gain},afade=t=out:st=39.76:d=0.24",
           "-movflags","+faststart","-metadata","title=Dumpster Fire | Prueba de sonido",str(temp)]
with sp.Popen(command, stdin=sp.PIPE) as proc:
    for i in range(N):
        proc.stdin.write(frame(i).tobytes())
    proc.stdin.close()
    if proc.wait():
        raise RuntimeError("Falló la codificación")
temp.replace(out)
print(out.resolve())
