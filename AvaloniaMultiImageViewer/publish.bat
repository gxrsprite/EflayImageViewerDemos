dotnet publish .\AvaloniaMemoryImageViewer.csproj -c Release -p:PublishProfile=NativeAot-win-x64

pause
dotnet publish .\AvaloniaMemoryImageViewer.csproj -c Release -r linux-x64 --self-contained true /p:PublishAot=true /p:PublishTrimmed=true