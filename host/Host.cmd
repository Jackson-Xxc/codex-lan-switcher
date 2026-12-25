@echo off
setlocal
"%~dp0runtime\python.exe" -I -B "%~dp0host.py" %*
exit /b %ERRORLEVEL%
