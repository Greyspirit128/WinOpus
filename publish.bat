@echo off
echo ========================================
echo  WinOpus Publish Script
echo ========================================
echo.

rem Clear only our own output folders (anything else in dist\ is kept)
if exist dist\framework-dependent rmdir /s /q dist\framework-dependent
if exist dist\self-contained-single-exe rmdir /s /q dist\self-contained-single-exe

echo [1/2] Framework-dependent (tiny, needs .NET 10 Desktop Runtime)...
dotnet publish -c Release -r win-x64 --no-self-contained -o dist\framework-dependent
if errorlevel 1 goto :error

echo.
echo [2/2] Self-contained single-file (larger, no runtime needed)...
dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true ^
  -o dist\self-contained-single-exe
if errorlevel 1 goto :error

echo.
echo Done!
echo   Framework-dependent : dist\framework-dependent\
echo   Self-contained      : dist\self-contained-single-exe\
echo.
pause
exit /b 0

:error
echo Build failed.
pause
exit /b 1
