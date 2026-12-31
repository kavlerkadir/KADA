Unicode true
ManifestDPIAware true
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "LogicLib.nsh"
Name "KADA"
!ifndef SURUM
  !define SURUM "0.0.0"
!endif
!ifndef CIKTI
  !define CIKTI "KADA-Windows.exe"
!endif
OutFile "..\cikti\${CIKTI}"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\Kada"
SetCompressor /SOLID lzma
!define KALDIR "Software\Microsoft\Windows\CurrentVersion\Uninstall\Kada"
!define MUI_ICON "..\src\Kada\Assets\kada.ico"
!define MUI_UNICON "..\src\Kada\Assets\kada.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\Kada.exe"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Turkish"
LangString YalnizX64 ${LANG_TURKISH} "KADA yalnızca 64 bit Windows 10 (1809) ve üstünde çalışır."
LangString YalnizX64 ${LANG_ENGLISH} "KADA needs 64-bit Windows 10 (1809) or later."
LangString YalnizArm ${LANG_TURKISH} "Bu paket ARM işlemcili Windows içindir. KADA-Windows-x64.exe dosyasını indir."
LangString YalnizArm ${LANG_ENGLISH} "This package is for Windows on ARM. Download KADA-Windows-x64.exe instead."

Function .onInit
!ifdef ARM64
  ${IfNot} ${IsNativeARM64}
    MessageBox MB_ICONSTOP "$(YalnizArm)" /SD IDOK
    Abort
  ${EndIf}
!endif
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastBuild} 17763
    MessageBox MB_ICONSTOP "$(YalnizX64)" /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section
  ; Yarım kalmış kaldırmada Kada.dll olmayabilir; o zaman Kada.exe yalnızca hata penceresi açar.
  IfFileExists "$INSTDIR\Kada.dll" 0 +2
    ExecWait '"$INSTDIR\Kada.exe" --kapat'
  nsExec::Exec 'taskkill /f /t /im Kada.exe'
  Pop $0
  Sleep 800
  ; Eski sürümün dosyaları tamamen silinir; ayarlar %APPDATA%\Kada içinde kalır.
  ; Klasör yalnızca Kada'nın kendi klasörüyse silinir (/D= ile başka yer verilmiş olabilir).
  StrCmp "$INSTDIR" "$LOCALAPPDATA\Programs\Kada" 0 +3
    SetOutPath "$TEMP"
    RMDir /r "$INSTDIR"
  SetOutPath "$INSTDIR"
  File /r "..\cikti\uygulama\*.*"
  CreateShortcut "$SMPROGRAMS\KADA.lnk" "$INSTDIR\Kada.exe"
  WriteUninstaller "$INSTDIR\Kaldir.exe"
  WriteRegStr HKCU "${KALDIR}" "DisplayName" "KADA"
  WriteRegStr HKCU "${KALDIR}" "DisplayVersion" "${SURUM}"
  WriteRegStr HKCU "${KALDIR}" "DisplayIcon" "$INSTDIR\Kada.exe"
  WriteRegStr HKCU "${KALDIR}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KALDIR}" "UninstallString" '"$INSTDIR\Kaldir.exe"'
  WriteRegStr HKCU "${KALDIR}" "QuietUninstallString" '"$INSTDIR\Kaldir.exe" /S'
  WriteRegDWORD HKCU "${KALDIR}" "NoModify" 1
  WriteRegDWORD HKCU "${KALDIR}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  ExecWait '"$INSTDIR\Kada.exe" --kapat'
  nsExec::Exec 'taskkill /f /t /im Kada.exe'
  Pop $0
  Sleep 800
  ; Excalibur yardımcısı Program Files'ta durduğu için kaldırırken de izin ister.
  IfFileExists "$PROGRAMFILES64\Kada\KadaMod.exe" 0 +2
    ExecShellWait "runas" "$PROGRAMFILES64\Kada\KadaMod.exe" "kaldir"
  !include "..\cikti\sil.nsh"
  Delete "$INSTDIR\Kaldir.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\KADA.lnk"
  Delete "$APPDATA\Kada\ayarlar.json"
  Delete "$APPDATA\Kada\claude.anahtar"
  Delete "$APPDATA\Kada\chatgpt.anahtar"
  Delete "$APPDATA\Kada\gemini.anahtar"
  Delete "$APPDATA\Kada\spotify.anahtar"
  Delete "$APPDATA\Kada\gunluk.txt"
  RMDir "$APPDATA\Kada"
  ; Kada'nın kendi YouTube Music tarayıcı verisi (oturum, önbellek)
  RMDir /r "$LOCALAPPDATA\Kada\YtMuzik"
  RMDir /r "$LOCALAPPDATA\Kada\Surukle"
  RMDir "$LOCALAPPDATA\Kada"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Kada"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" "Kada"
  DeleteRegKey HKCU "Software\Kada"
  DeleteRegKey HKCU "${KALDIR}"
SectionEnd
