Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "Sections.nsh"
!ifndef REGKEY
  !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ServerInspection.Desktop"
!endif
!ifndef SETUPOUT
  !define SETUPOUT "..\dist\ServerInspection-Setup-x64.exe"
!endif
!define APPBIN "app-0.6.1"
!define RELEASE "0.6.1"
!define COMPANY "巡航"
!define PRODUCT "巡航服务器巡检"
Name "${PRODUCT}"
OutFile "${SETUPOUT}"
InstallDir "$LOCALAPPDATA\ServerInspection"
InstallDirRegKey HKCU "${REGKEY}" "InstallLocation"
BrandingText "Server Inspection 0.6.1"
VIProductVersion "0.6.1.0"
VIAddVersionKey /LANG=2052 "ProductName" "${PRODUCT}"
VIAddVersionKey /LANG=2052 "FileDescription" "巡航服务器巡检 安装程序"
VIAddVersionKey /LANG=2052 "LegalCopyright" "Copyright (c) 2026 Server Inspection"
VIAddVersionKey /LANG=2052 "CompanyName" "${COMPANY}"
VIAddVersionKey /LANG=2052 "FileVersion" "0.6.1"
VIAddVersionKey /LANG=2052 "ProductVersion" "0.6.1"
!define MUI_ICON "inspection.ico"
!define MUI_UNICON "inspection.ico"
!define MUI_ABORTWARNING
!define MUI_UNABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_WELCOMEPAGE_TITLE "安装巡航服务器巡检"
!define MUI_WELCOMEPAGE_TEXT "将安装原生 Windows 客户端与内置运行时。安装过程不访问互联网，也不连接待巡检服务器。$\r$\n$\r$\n继续前，请关闭正在运行的巡航客户端。"
!define MUI_DIRECTORYPAGE_TEXT_TOP "选择本机安装位置。应用文件夹最后一级必须是 ServerInspection；更新会沿用之前的位置。卸载时会保留配置和历史数据。"
!define MUI_FINISHPAGE_RUN_FUNCTION OpenDesktop
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "打开巡航桌面客户端"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_FINISHPAGE_TEXT "巡航已安装。它会打开自己的 Windows 窗口，不会跳转到浏览器。首次打开不会显示演示数据，也不会自动巡检。"
!define MUI_UNCONFIRMPAGE_TEXT_TOP "即将卸载巡航客户端及其快捷方式。配置、服务器资产和巡检历史会保留。"
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE CheckDirectory
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "SimpChinese"

Var PrevRoot
Var PrevVersion
Var LegacyRelease
Var GuardMessage
Var GuardCode
Var StartLink
Var DeskLink

Function .onInit
  SetRegView 64
  SetShellVarContext current
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "此安装包仅支持 Windows x64。"
    SetErrorLevel 1
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "需要受支持的 Windows 10 或更新版本。"
    SetErrorLevel 1
    Abort
  ${EndIf}
  ReadRegStr $PrevRoot HKCU "${REGKEY}" "InstallLocation"
  ReadRegStr $PrevVersion HKCU "${REGKEY}" "DisplayVersion"
  ReadRegStr $LegacyRelease HKCU "${REGKEY}" "PreviousLegacy"
  ${If} $PrevVersion == "0.4.0"
    StrCpy $LegacyRelease "0.4.0"
  ${ElseIf} $PrevVersion == "0.5.0"
    ${If} $LegacyRelease == "0.4.0"
      StrCpy $LegacyRelease "0.4.0;0.5.0"
    ${Else}
      StrCpy $LegacyRelease "0.5.0"
    ${EndIf}
  ${ElseIf} $PrevVersion == "0.6.0"
    ${If} $LegacyRelease == "0.4.0;0.5.0"
      StrCpy $LegacyRelease "0.4.0;0.5.0;0.6.0"
    ${ElseIf} $LegacyRelease == "0.5.0"
      StrCpy $LegacyRelease "0.5.0;0.6.0"
    ${ElseIf} $LegacyRelease == "0.4.0"
      StrCpy $LegacyRelease "0.4.0;0.6.0"
    ${Else}
      StrCpy $LegacyRelease "0.6.0"
    ${EndIf}
  ${EndIf}
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /oname=InstallGuard.exe "..\dist\native-install-guard.exe"
  Call RememberDesktopChoice
FunctionEnd

Function ValidateDirectory
  StrCpy $GuardCode 0
  StrCpy $GuardMessage ""
  ${If} $PrevRoot != ""
  ${AndIf} $PrevRoot != $INSTDIR
    StrCpy $GuardCode 1
    StrCpy $GuardMessage "已安装的巡航位于其他位置。请沿用之前的目录。"
    Return
  ${EndIf}
  ${If} $PrevRoot == ""
    IfFileExists "$INSTDIR\Uninstall.exe" 0 +4
    StrCpy $GuardCode 1
    StrCpy $GuardMessage "所选目录已含其他卸载程序，无法确认归属。请选择其他目录。"
    Return
  ${EndIf}
  nsExec::ExecToStack /TIMEOUT=15000 '"$PLUGINSDIR\InstallGuard.exe" preflight "$INSTDIR"'
  Pop $GuardCode
  Pop $GuardMessage
FunctionEnd

Function CheckDirectory
  Call ValidateDirectory
  ${If} $GuardCode != 0
    MessageBox MB_ICONEXCLAMATION "安装目录不可用。$\r$\n$GuardMessage"
    Abort
  ${EndIf}
FunctionEnd

Function OpenDesktop
  SetOutPath "$INSTDIR\workspace"
  ExecShell "open" "$INSTDIR\${APPBIN}\ServerInspection.exe"
FunctionEnd

Section "巡航桌面客户端（必选）" SecApp
  SectionIn RO
  Call ValidateDirectory
  ${If} $GuardCode != 0
    DetailPrint "无法继续：$GuardMessage"
    IfSilent +2
    MessageBox MB_ICONSTOP "无法安装巡航。$\r$\n$GuardMessage"
    SetErrorLevel 1
    Abort
  ${EndIf}
  SetOutPath "$INSTDIR\${APPBIN}"
  SetOverwrite on
  File /oname=ServerInspection.exe "..\dist\native-app.exe"
  File /oname=node.exe "..\dist\node-v24.24.0-win-x64.stage"
  File "..\README.md"
  File "..\config.example.json"
  File "..\fleet-template.csv"
  File "..\notifications.example.json"
  File "NODE-LICENSE.txt"
  SetOutPath "$INSTDIR\${APPBIN}\src"
  File "..\src\*.mjs"
  SetOutPath "$INSTDIR\${APPBIN}\web"
  File "..\web\*.html"
  File "..\web\*.css"
  File "..\web\*.js"
  SetOutPath "$INSTDIR\${APPBIN}\linux-agent"
  File "..\linux-agent\inspection-agent.py"
  File "..\linux-agent\inspection-agent.service"
  File "..\linux-agent\agent.env.example"
  File "..\linux-agent\server-inspection-manager.service"
  DetailPrint "验证内置运行时和安装文件…"
  nsExec::ExecToStack /TIMEOUT=25000 '"$PLUGINSDIR\InstallGuard.exe" seal "$INSTDIR"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode != 0
    DetailPrint "安装验证失败：$GuardMessage"
    IfSilent +2
    MessageBox MB_ICONSTOP "安装文件验证失败。$\r$\n$GuardMessage"
    SetErrorLevel 2
    Abort
  ${EndIf}
  SetOutPath "$INSTDIR\workspace"
  SetOverwrite off
  File "..\config.example.json"
  SetOverwrite on
  SetOutPath "$INSTDIR"
  File /oname=InstallGuard.exe "..\dist\native-install-guard.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${REGKEY}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${REGKEY}" "Publisher" "${COMPANY}"
  WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "${RELEASE}"
  WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\${APPBIN}\ServerInspection.exe"
  WriteRegStr HKCU "${REGKEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKCU "${REGKEY}" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
  WriteRegStr HKCU "${REGKEY}" "PreviousLegacy" "$LegacyRelease"
  WriteRegDWORD HKCU "${REGKEY}" "EstimatedSize" 92000
  WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
!ifdef QA
  WriteRegDWORD HKCU "${REGKEY}" "SystemComponent" 1
!endif
SectionEnd

Section "开始菜单快捷方式" SecStart
!ifdef QA
  StrCpy $StartLink "$INSTDIR\Test-Shortcuts\Start\巡航服务器巡检.lnk"
  CreateDirectory "$INSTDIR\Test-Shortcuts\Start"
!else
  StrCpy $StartLink "$SMPROGRAMS\巡航\巡航服务器巡检.lnk"
  CreateDirectory "$SMPROGRAMS\巡航"
!endif
  SetOutPath "$INSTDIR\workspace"
  CreateShortCut "$StartLink" "$INSTDIR\${APPBIN}\ServerInspection.exe"
  WriteRegStr HKCU "${REGKEY}" "StartShortcut" "$StartLink"
SectionEnd

Section /o "桌面快捷方式" SecDesktop
!ifdef QA
  StrCpy $DeskLink "$INSTDIR\Test-Shortcuts\Desktop\巡航服务器巡检.lnk"
  CreateDirectory "$INSTDIR\Test-Shortcuts\Desktop"
!else
  StrCpy $DeskLink "$DESKTOP\巡航服务器巡检.lnk"
!endif
  SetOutPath "$INSTDIR\workspace"
  CreateShortCut "$DeskLink" "$INSTDIR\${APPBIN}\ServerInspection.exe"
  WriteRegStr HKCU "${REGKEY}" "DesktopShortcut" "$DeskLink"
SectionEnd

Function RememberDesktopChoice
  ${If} $PrevVersion != "0.4.0"
  ${AndIf} $PrevVersion != "0.5.0"
  ${AndIf} $PrevVersion != "0.6.0"
  ${AndIf} $PrevVersion != "${RELEASE}"
    Return
  ${EndIf}
  ${If} $PrevRoot == ""
    Return
  ${EndIf}
!ifdef QA
  StrCpy $DeskLink "$PrevRoot\Test-Shortcuts\Desktop\巡航服务器巡检.lnk"
!else
  StrCpy $DeskLink "$DESKTOP\巡航服务器巡检.lnk"
!endif
  IfFileExists "$DeskLink" 0 end
  nsExec::ExecToStack /TIMEOUT=5000 '"$PLUGINSDIR\InstallGuard.exe" desktop-link "$PrevRoot" "$DeskLink"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode == 0
    !insertmacro SelectSection ${SecDesktop}
  ${EndIf}
end:
FunctionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $PrevRoot HKCU "${REGKEY}" "InstallLocation"
  ReadRegStr $PrevVersion HKCU "${REGKEY}" "DisplayVersion"
  ${If} $PrevRoot != $INSTDIR
  ${OrIf} $PrevVersion != "${RELEASE}"
    IfSilent +2
    MessageBox MB_ICONSTOP "未找到与此卸载程序对应的安装。请在 Windows 已安装的应用中选择巡航。"
    SetErrorLevel 3
    Abort
  ${EndIf}
FunctionEnd

Section "Uninstall"
  ReadRegStr $LegacyRelease HKCU "${REGKEY}" "PreviousLegacy"
  ReadRegStr $StartLink HKCU "${REGKEY}" "StartShortcut"
  ReadRegStr $DeskLink HKCU "${REGKEY}" "DesktopShortcut"
  SetOutPath "$TEMP"
  nsExec::ExecToStack /TIMEOUT=25000 '"$INSTDIR\InstallGuard.exe" remove "$INSTDIR" "$LegacyRelease"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode != 0
    DetailPrint "未卸载：$GuardMessage"
    IfSilent +2
    MessageBox MB_ICONSTOP "未能卸载巡航。请先关闭巡航客户端再试。$\r$\n$GuardMessage"
    SetErrorLevel 4
    Abort
  ${EndIf}
  ${If} $GuardMessage != ""
    DetailPrint "$GuardMessage"
  ${EndIf}
!ifdef QA
  ${If} $StartLink == "$INSTDIR\Test-Shortcuts\Start\巡航服务器巡检.lnk"
    Delete "$StartLink"
  ${EndIf}
  ${If} $DeskLink == "$INSTDIR\Test-Shortcuts\Desktop\巡航服务器巡检.lnk"
    Delete "$DeskLink"
  ${EndIf}
  RMDir "$INSTDIR\Test-Shortcuts\Start"
  RMDir "$INSTDIR\Test-Shortcuts\Desktop"
  RMDir "$INSTDIR\Test-Shortcuts"
!else
  ${If} $StartLink == "$SMPROGRAMS\巡航\巡航服务器巡检.lnk"
    Delete "$StartLink"
  ${EndIf}
  ${If} $DeskLink == "$DESKTOP\巡航服务器巡检.lnk"
    Delete "$DeskLink"
  ${EndIf}
  RMDir "$SMPROGRAMS\巡航"
!endif
  Delete "$INSTDIR\InstallGuard.exe"
  Delete "$INSTDIR\Uninstall.exe"
  DeleteRegKey HKCU "${REGKEY}"
  RMDir "$INSTDIR"
  SetErrorLevel 0
SectionEnd
