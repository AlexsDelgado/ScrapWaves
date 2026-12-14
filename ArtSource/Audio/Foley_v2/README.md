# Dumpster Fire · Foley V2

Doce propuestas para escuchar y editar. Se mantienen fuera de Unity. Las versiones anteriores siguen en Foley_v1.

## Audición

- Escucha_v2.wav reúne las doce propuestas en orden numérico. La carga del dron enlaza directamente con su disparo.
- Comparacion_v1_v2.wav alterna V1 y V2 para cada evento. Se emparejó el nivel de cada par en esta escucha para facilitar la comparación.
- En Audacity, importá el TXT homónimo como pista de etiquetas. Para editar un solo efecto, abrí juntos los WAV de su subcarpeta Capas y mantenelos alineados en cero. El LOF de cada mezcla también lista las pistas.

## Criterios de revisión

| ID | Evento | Qué evaluar |
| --- | --- | --- |
| 05 y 06 | Dron | Motor en ascenso durante 2 s, acento en el último medio segundo y descarga de aire. |
| 10 y 11 | Cañón | Impacto corto para repetición. La habilidad concentra los proyectiles en una descarga. |
| 16 y 17 | Mortero | Los primeros 310 ms del impacto son idénticos a V1. La nueva cola pierde el traqueteo y deja un retumbo grave. La marca combina un barrido y un cierre. |
| 19 | Cuchilla | Contacto con metal seguido de un arrastre breve. Evaluar junto al barrido 18. |
| 24 | Lanzallamas | Expansión de 0,6 s y caída hasta los 0,85 s. |
| 25 | Munición baja | Un clic seco con retorno breve en lugar del doble aviso. |
| 26 y 27 | Pickup y subida de nivel | Encastre corto frente a tres etapas y un remate más pesado. |
| 30 | Salida lista | Destrabe seguido de una campana industrial. Evaluar después de la batería 29. |

## Decisiones

- Dejar en silencio 07 Stalker, 08 Destroyer y 23 impacto del lanzallamas. Sus pruebas V1 quedan como archivo.
- Conservar 09, 12–15, 18, 20–22, 28 y 29 para otra revisión antes de integrar.
- Mantener los sonidos del jugador que ya están en GameplayScene.

## Material

Se usaron grabaciones CC0 de [68 Workshop Sounds de bart](https://opengameart.org/content/68-workshop-sounds), muestras de Foley_v1/Fuentes y fragmentos del propio proyecto. En capas.csv los nombres del taller corresponden a los originales sin el prefijo “workshop - ” y con guiones bajos por espacios. Los reflejos se procesaron a partir de la mezcla. Los nombres aire y compresor corresponden a dash_B_swish y dash_A_impulso_neumatico. Las claves v1_canon, v1_tubo, v1_mortero y v1_llama corresponden a 09, 15, 16 y 22 de V1.
