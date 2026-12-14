# Dumpster Fire · Pruebas de Foley 01

Son 30 eventos con 33 mezclas mono a 48 kHz y 16 bits. Las tomas están fuera de Assets para poder probarlas antes de reemplazar el audio del juego. Se editaron por lotes con FFmpeg, Python y SciPy. No se usó el generador PS1.

## Escuchar y editar

1. Abrí uno de los cuatro WAV Escucha en Audacity. Para identificar cada evento, importá como etiquetas el TXT del mismo nombre. El dron dispara al terminar la carga. La prueba del lanzallamas repite dos veces el loop y desvanece el final solo en la escucha.
2. En cada carpeta de familia están los WAV individuales. Para editar un efecto, arrastrá juntos a un proyecto vacío todos los WAV de su subcarpeta Capas. Ya están alineados desde cero y ajustados de volumen. También se incluye una lista LOF con rutas relativas por mezcla.
3. Mantené el volumen de las pistas en 0 dB y evitá normalizarlas por separado para reconstruir la mezcla. Guardá tu versión en AUP3 antes de exportar.

## Prueba de juego pendiente

- Vida A, B y C varían el contacto y el arnés. Comparar primero con el dash del jugador y después con varios impactos seguidos.
- El bloqueo y la rotura tienen el mismo arranque. Elegir solo uno por golpe según las cargas que queden. El Overheat puede consumir escudo. En ese caso probar sumar la pista fuego al bloqueo o la rotura, sin reproducir daño a la vida. La escena aplica el daño superior cada 2 s.
- El dron base apunta 2 s y su aviso visual ocupa los últimos 0,5 s. Interrumpir la carga si pierde el objetivo. El Stalker tiene 0,8 s de anticipación en su prefab.
- El Destroyer comienza a succionar en BeginSuction sin pausa previa. La toma de 1,12 s es una propuesta para anticiparlo. Requiere un disparador anterior si se quiere avisar antes del efecto.
- En el lanzallamas separar el encendido del loop de 2 s. En la cuchilla sumar el impacto al barrido únicamente si conecta. La ráfaga del cañón ya contiene tres pulsos.

## Fuentes

Los cuatro bancos se publicaron como CC0 en OpenGameArt. Las 41 muestras de Fuentes son copias de trabajo con conversión a mono, ajuste de pico y recorte inicial. El archivo capas.csv identifica las muestras utilizadas en cada pista.

| Clave | Banco | Archivo original |
| --- | --- | --- |
| hitNN | [37 hits/punches · Independent.nu](https://opengameart.org/content/37-hitspunches) | hitNN.mp3.flac |
| mNN, gNN, wNN, chain | [27 Metal Audio Samples · Black Lodge Games](https://opengameart.org/content/27-metal-audio-samples-sfx) | dull_metal_collision_NN, metal_grit_NN, wobble_NN, rapid_clangs_01 |
| cl, l, k, r, sq | [Mechanical Sounds · Brian MacIntosh](https://opengameart.org/content/mechanical-sounds) | clank1, lightclunk1, lightclunk2, rattle1, squeakyclick1 |
| fire | [Fire Crackling](https://opengameart.org/content/fire-crackling) | fire-1.wav |
