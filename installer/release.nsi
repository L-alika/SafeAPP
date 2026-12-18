Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "Sections.nsh"
!include "nsDialogs.nsh"
!include "FileFunc.nsh"
!ifndef GUARD_FILE
  !define GUARD_FILE "..\dist\native-install-guard.exe"
!endif
!ifndef APP_FILE
  !define APP_FILE "..\dist\native-app.exe"
!endif
!ifndef REGKEY
  !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ServerInspection.Desktop"
!endif
!ifndef SETUPOUT
  !define SETUPOUT "..\dist\ServerInspection-Setup-x64.exe"
!endif
!define APPBIN "app-0.6.3"
!define RELEASE "0.6.3"
!define COMPANY "巡航"
!define PRODUCT "巡航服务器巡检"
Name "${PRODUCT}"
OutFile "${SETUPOUT}"
InstallDir "$LOCALAPPDATA\ServerInspection"
InstallDirRegKey HKCU "${REGKEY}" "InstallLocation"
BrandingText "Server Inspection 0.6.3"
VIProductVersion "0.6.3.0"
VIAddVersionKey /LANG=2052 "ProductName" "${PRODUCT}"
VIAddVersionKey /LANG=2052 "FileDescription" "巡航服务器巡检 安装程序"
VIAddVersionKey /LANG=2052 "LegalCopyright" "Copyright (c) 2026 Server Inspection"
VIAddVersionKey /LANG=2052 "CompanyName" "${COMPANY}"
VIAddVersionKey /LANG=2052 "FileVersion" "0.6.3"
VIAddVersionKey /LANG=2052 "ProductVersion" "0.6.3"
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
!define MUI_UNCONFIRMPAGE_TEXT_TOP "即将卸载巡航客户端及其快捷方式。默认保留配置、服务器资产和巡检历史。"
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE CheckDirectory
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
UninstPage custom un.DataPage un.DataLeave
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
Var UninstallLink
Var DeleteMode
Var DeleteCheck
Var DeleteNotice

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
  ${OrIf} $PrevVersion == "0.5.0"
  ${OrIf} $PrevVersion == "0.6.0"
  ${OrIf} $PrevVersion == "0.6.1"
  ${OrIf} $PrevVersion == "0.6.2"
    ${If} $LegacyRelease == ""
      StrCpy $LegacyRelease "$PrevVersion"
    ${Else}
      StrCpy $LegacyRelease "$LegacyRelease;$PrevVersion"
    ${EndIf}
  ${EndIf}
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /oname=InstallGuard.exe "${GUARD_FILE}"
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
  File /oname=ServerInspection.exe "${APP_FILE}"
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
  File /oname=InstallGuard.exe "${GUARD_FILE}"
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
  WriteRegDWORD HKCU "${REGKEY}" "VersionMajor" 0
  WriteRegDWORD HKCU "${REGKEY}" "VersionMinor" 6
  WriteRegDWORD HKCU "${REGKEY}" "Language" 2052
  WriteRegStr HKCU "${REGKEY}" "URLInfoAbout" "https://github.com/L-alika/SafeAPP"
  WriteRegStr HKCU "${REGKEY}" "HelpLink" "https://github.com/L-alika/SafeAPP/blob/main/README.md"
  WriteRegStr HKCU "${REGKEY}" "Comments" "本地服务器巡检、告警、日报和 AI 总结"
  WriteRegStr HKCU "${REGKEY}" "Readme" "$INSTDIR\${APPBIN}\README.md"
  WriteRegStr HKCU "${REGKEY}" "InstallSource" "$EXEDIR"
  ${GetTime} "" "L" $0 $1 $2 $3 $4 $5 $6
  WriteRegStr HKCU "${REGKEY}" "InstallDate" "$2$1$0"
  WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
!ifdef QA
  WriteRegDWORD HKCU "${REGKEY}" "SystemComponent" 1
!endif
SectionEnd

Section "开始菜单快捷方式" SecStart
!ifdef QA
  StrCpy $StartLink "$INSTDIR\Test-Shortcuts\Start\巡航服务器巡检.lnk"
  StrCpy $UninstallLink "$INSTDIR\Test-Shortcuts\Start\卸载巡航.lnk"
!else
  StrCpy $StartLink "$SMPROGRAMS\巡航\巡航服务器巡检.lnk"
  StrCpy $UninstallLink "$SMPROGRAMS\巡航\卸载巡航.lnk"
!endif
  nsExec::ExecToStack /TIMEOUT=5000 '"$PLUGINSDIR\InstallGuard.exe" shortcut-ready "$INSTDIR" "$StartLink"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode == 0
    !ifdef QA
      CreateDirectory "$INSTDIR\Test-Shortcuts\Start"
    !else
      CreateDirectory "$SMPROGRAMS\巡航"
    !endif
    SetOutPath "$INSTDIR\workspace"
    ClearErrors
    CreateShortCut "$StartLink" "$INSTDIR\${APPBIN}\ServerInspection.exe"
    ${IfNot} ${Errors}
      WriteRegStr HKCU "${REGKEY}" "StartShortcut" "$StartLink"
    ${Else}
      DetailPrint "无法创建开始菜单应用快捷方式。"
    ${EndIf}
  ${Else}
    DetailPrint "保留开始菜单同名文件：$GuardMessage"
  ${EndIf}
  nsExec::ExecToStack /TIMEOUT=5000 '"$PLUGINSDIR\InstallGuard.exe" shortcut-ready "$INSTDIR" "$UninstallLink"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode == 0
    !ifdef QA
      CreateDirectory "$INSTDIR\Test-Shortcuts\Start"
    !else
      CreateDirectory "$SMPROGRAMS\巡航"
    !endif
    SetOutPath "$INSTDIR"
    ClearErrors
    CreateShortCut "$UninstallLink" "$INSTDIR\Uninstall.exe"
    ${IfNot} ${Errors}
      WriteRegStr HKCU "${REGKEY}" "UninstallShortcut" "$UninstallLink"
    ${Else}
      DetailPrint "无法创建开始菜单卸载快捷方式。"
    ${EndIf}
  ${Else}
    DetailPrint "保留开始菜单同名卸载文件：$GuardMessage"
  ${EndIf}
SectionEnd

Section /o "桌面快捷方式" SecDesktop
!ifdef QA
  StrCpy $DeskLink "$INSTDIR\Test-Shortcuts\Desktop\巡航服务器巡检.lnk"
!else
  StrCpy $DeskLink "$DESKTOP\巡航服务器巡检.lnk"
!endif
  nsExec::ExecToStack /TIMEOUT=5000 '"$PLUGINSDIR\InstallGuard.exe" shortcut-ready "$INSTDIR" "$DeskLink"'
  Pop $GuardCode
  Pop $GuardMessage
  ${If} $GuardCode == 0
    !ifdef QA
      CreateDirectory "$INSTDIR\Test-Shortcuts\Desktop"
    !endif
    SetOutPath "$INSTDIR\workspace"
    ClearErrors
    CreateShortCut "$DeskLink" "$INSTDIR\${APPBIN}\ServerInspection.exe"
    ${IfNot} ${Errors}
      WriteRegStr HKCU "${REGKEY}" "DesktopShortcut" "$DeskLink"
    ${Else}
      DetailPrint "无法创建桌面快捷方式。"
    ${EndIf}
  ${Else}
    DetailPrint "保留桌面同名文件：$GuardMessage"
  ${EndIf}
SectionEnd

Function RememberDesktopChoice
  ${If} $PrevVersion != "0.4.0"
  ${AndIf} $PrevVersion != "0.5.0"
  ${AndIf} $PrevVersion != "0.6.0"
  ${AndIf} $PrevVersion != "0.6.1"
  ${AndIf} $PrevVersion != "0.6.2"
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
  StrCpy $DeleteMode "preserve"
  ReadRegStr $PrevRoot HKCU "${REGKEY}" "InstallLocation"
  ReadRegStr $PrevVersion HKCU "${REGKEY}" "DisplayVersion"
  ${If} $PrevRoot != $INSTDIR
  ${OrIf} $PrevVersion != "${RELEASE}"
    IfSilent +2
    MessageBox MB_ICONSTOP "未找到与此卸载程序对应的安装。请在 Windows 已安装的应用中选择巡航。"
    SetErrorLevel 3
    Abort
  ${EndIf}
!ifdef QA
  IfSilent 0 qa_done
  ${un.GetParameters} $0
  ClearErrors
  ${un.GetOptions} "$0" "/QA-DELETE-WORKSPACE" $1
  IfErrors qa_done
  StrCpy $DeleteMode "qa-confirm"
qa_done:
!endif
FunctionEnd

Function un.DataPage
  !insertmacro MUI_HEADER_TEXT "选择用户数据处理方式" "默认保留配置、巡检历史和 AI 总结"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  ${NSD_CreateLabel} 0 8u 100% 25u "卸载程序文件不影响已登记服务器、历史、邮箱和模型设置。以后重新安装时可继续使用。"
  Pop $0
  ${NSD_CreateCheckbox} 0 48u 100% 15u "永久清除巡航管理的用户数据（不可恢复）"
  Pop $DeleteCheck
  ${NSD_Uncheck} $DeleteCheck
  ${NSD_CreateLabel} 12u 72u 95% 46u "仅清除安装工作区内已知的程序数据。手动保存的报告或未识别文件会保留。检测到链接或占用时停止清理。选择清除后还会要求你再次确认。"
  Pop $0
  nsDialogs::Show
FunctionEnd

Function un.DataLeave
  ${NSD_GetState} $DeleteCheck $0
  StrCpy $DeleteMode "preserve"
  ${If} $0 == ${BST_CHECKED}
    StrCpy $DeleteMode "confirm"
  ${EndIf}
FunctionEnd

Function un.RemoveLink
  Exch $0
  nsExec::ExecToStack /TIMEOUT=5000 '"$INSTDIR\InstallGuard.exe" remove-shortcut "$INSTDIR" "$0"'
  Pop $GuardCode
  Pop $GuardMessage
  Pop $0
  ${If} $GuardCode != 0
  ${AndIf} $GuardCode != 6
    DetailPrint "无法安全清理快捷方式：$GuardMessage"
    IfSilent +2
    MessageBox MB_ICONSTOP "程序文件已处理，但快捷方式清理失败。卸载登记保留，请重试。$\r$\n$GuardMessage"
    SetErrorLevel 4
    Abort
  ${EndIf}
  ${If} $GuardCode == 6
    DetailPrint "保留不属于巡航的同名快捷方式。"
  ${EndIf}
FunctionEnd

Section "Uninstall"
  ReadRegStr $LegacyRelease HKCU "${REGKEY}" "PreviousLegacy"
  SetOutPath "$TEMP"
  nsExec::ExecToStack '"$INSTDIR\InstallGuard.exe" remove "$INSTDIR" "$LegacyRelease" "${REGKEY}" "$DeleteMode"'
  Pop $GuardCode
  Pop $GuardMessage
  StrCpy $DeleteNotice ""
  ${If} $GuardCode != 0
  ${AndIf} $GuardCode != 10
  ${AndIf} $GuardCode != 11
  ${AndIf} $GuardCode != 12
    DetailPrint "未卸载：$GuardMessage"
    IfSilent +2
    MessageBox MB_ICONSTOP "未能完成卸载。登记保留；请关闭巡航，检查链接、占用、只读属性及权限后重试。$\r$\n$GuardMessage"
    SetErrorLevel 4
    Abort
  ${EndIf}
  ${If} $DeleteMode != "preserve"
    ${If} $GuardCode == 10
    ${OrIf} $GuardCode == 12
      StrCpy $DeleteNotice "已清除巡航管理的数据；保留了未识别的文件或目录，请按需人工检查工作区。"
    ${Else}
      StrCpy $DeleteNotice "巡航管理的用户数据已清除。"
    ${EndIf}
  ${EndIf}
  ${If} $GuardCode == 11
  ${OrIf} $GuardCode == 12
    StrCpy $DeleteNotice "$DeleteNotice$\r$\n无法核实的旧版程序目录已保留。"
  ${EndIf}
  ${If} $DeleteNotice != ""
    DetailPrint "$DeleteNotice"
  ${EndIf}
!ifdef QA
  Push "$INSTDIR\Test-Shortcuts\Start\巡航服务器巡检.lnk"
  Call un.RemoveLink
  Push "$INSTDIR\Test-Shortcuts\Start\卸载巡航.lnk"
  Call un.RemoveLink
  Push "$INSTDIR\Test-Shortcuts\Desktop\巡航服务器巡检.lnk"
  Call un.RemoveLink
  RMDir "$INSTDIR\Test-Shortcuts\Start"
  RMDir "$INSTDIR\Test-Shortcuts\Desktop"
  RMDir "$INSTDIR\Test-Shortcuts"
!else
  Push "$SMPROGRAMS\巡航\巡航服务器巡检.lnk"
  Call un.RemoveLink
  Push "$SMPROGRAMS\巡航\卸载巡航.lnk"
  Call un.RemoveLink
  Push "$DESKTOP\巡航服务器巡检.lnk"
  Call un.RemoveLink
  RMDir "$SMPROGRAMS\巡航"
!endif
  ClearErrors
  Delete "$INSTDIR\Uninstall.exe"
  ${If} ${Errors}
    IfSilent +2
    MessageBox MB_ICONSTOP "无法清除卸载程序。请关闭占用文件的程序再试。"
    SetErrorLevel 4
    Abort
  ${EndIf}
  ClearErrors
  DeleteRegKey HKCU "${REGKEY}"
  ${If} ${Errors}
    IfSilent +2
    MessageBox MB_ICONSTOP "卸载登记未能清理，请重新安装后重试。"
    SetErrorLevel 4
    Abort
  ${EndIf}
  ClearErrors
  Delete "$INSTDIR\InstallGuard.exe"
  ${If} ${Errors}
    IfSilent +2
    MessageBox MB_ICONEXCLAMATION "安装守卫文件仍被占用，已保留；其他程序文件和登记已清除。"
    SetErrorLevel 4
    Abort
  ${EndIf}
  RMDir "$INSTDIR"
  ${If} $DeleteNotice != ""
    IfSilent +2
    MessageBox MB_ICONINFORMATION "$DeleteNotice"
  ${EndIf}
  SetErrorLevel 0
SectionEnd
