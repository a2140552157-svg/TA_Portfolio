@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo 正在启动四级联 FFT 海洋本地服务: http://localhost:8765
start "" http://localhost:8765
python -m http.server 8765
