@echo off
setlocal
cd /d "%~dp0..\.."
echo [1/2] Capturando gameplay y audio en Unity...
python Tools\FoleyReview\run.py
if errorlevel 1 goto error
echo [2/2] Verificando los 20 sonidos y exportando el video...
python Tools\FoleyReview\encode.py
if errorlevel 1 goto error
echo Video terminado en Builds\FoleyReview\DumpsterFire_SFX.mp4
exit /b 0
:error
echo No se completo la captura. Revisar Builds\FoleyReview\review.log y compiler.txt.
pause
exit /b 1
