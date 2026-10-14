# Tao shortcut tren Desktop de chay PharmaChat
$desktopPath = [Environment]::GetFolderPath("Desktop")
$targetPath = Join-Path $PSScriptRoot "..\scripts\start.bat"
$shortcutPath = Join-Path $desktopPath "PharmaChat.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $targetPath
$shortcut.WorkingDirectory = Join-Path $PSScriptRoot ".."
$shortcut.Description = "PharmaChat - AI Agent Chat cho Duoc Pham"
$shortcut.IconLocation = "shell32.dll,14"
$shortcut.Save()

Write-Host "Da tao shortcut tren Desktop: $shortcutPath"
Write-Host "Double-click de chay PharmaChat!"
