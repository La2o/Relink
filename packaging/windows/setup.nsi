Unicode True
RequestExecutionLevel user
ManifestDPIAware True
SetCompressor zlib
!include "MUI2.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\La2o.Relink"
!define SHELL "Software\Classes"
!define HOME "$LOCALAPPDATA\Programs\Relink"
!define LOGO "..\..\src\Relink.Desktop\Relink.ico"

Name "Relink"
OutFile "..\..\artifacts\Relink-Windows-x64-Setup.exe"
InstallDir "${HOME}"
BrandingText "Relink v${VERSION} - Created by La2o"
VIProductVersion "${NUMERICVERSION}.0"
VIAddVersionKey "ProductName" "Relink"
VIAddVersionKey "FileDescription" "Relink Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "2026 La2o and contributors"

!define MUI_ICON "${LOGO}"
!define MUI_UNICON "${LOGO}"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_TEXT_TOP "Click Install to add Relink to your Start menu. Leave the second box checked to use Relink when you right-click a file or folder."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Relink.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open Relink"
!define MUI_FINISHPAGE_TEXT "Relink is ready. Click Finish and choose 'Try an example' to practice with sample files.$\r$\n$\r$\nCreated by La2o.$\r$\n$\r$\nFree for noncommercial use. Commercial use requires a paid license."
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro SetMenu Kind
  WriteRegStr HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect" "" "What depends on this?"
  WriteRegStr HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect" "Icon" '"$INSTDIR\Relink.exe",0'
  WriteRegStr HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect" "MultiSelectModel" "Single"
  WriteRegStr HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect\command" "" '"$INSTDIR\Relink.exe" "%1"'
!macroend
!macro ClearMenu Kind
  ReadRegStr $0 HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect\command" ""
  ${If} $0 == '"$INSTDIR\Relink.exe" "%1"'
    DeleteRegKey HKCU "${SHELL}\${Kind}\shell\La2o.Relink.Inspect"
  ${EndIf}
!macroend

!macro RequireClosed Name
  ${If} ${FileExists} "$INSTDIR\${Name}"
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\${Name}", i 0x40000000, i 1, p 0, i 3, i 0x80, p 0) p.r2'
    ${If} $2 == -1
      MessageBox MB_ICONSTOP "Windows cannot update ${Name}. Close Relink and try again." /SD IDOK
      SetErrorLevel 1
      Abort
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r2)'
  ${EndIf}
!macroend

!macro CheckAppFiles
  !insertmacro RequireClosed "Relink.exe"
  !insertmacro RequireClosed "relink-cli.exe"
  !insertmacro RequireClosed "libSkiaSharp.dll"
  !insertmacro RequireClosed "libHarfBuzzSharp.dll"
  !insertmacro RequireClosed "av_libglesv2.dll"
!macroend

Section "Relink and Start menu shortcut" Program
  SectionIn RO
  SetRegView 64
  SetShellVarContext current
  !insertmacro CheckAppFiles
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File /r "${PAYLOAD}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Relink.lnk" "$INSTDIR\Relink.exe"
  WriteRegStr HKCU "${ARP}" "DisplayName" "Relink"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "Publisher" "La2o"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" '"$INSTDIR\Relink.exe",0'
  WriteRegStr HKCU "${ARP}" "URLInfoAbout" "https://github.com/La2o/Relink"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
SectionEnd

Section "Add 'What depends on this?' to the right-click menu" Menus
  !insertmacro SetMenu "*"
  !insertmacro SetMenu "Directory"
SectionEnd

Section -Finish
  ${If} ${SectionIsSelected} ${Menus}
    WriteRegDWORD HKCU "${ARP}" "ExplorerMenus" 1
  ${Else}
    !insertmacro ClearMenu "*"
    !insertmacro ClearMenu "Directory"
    WriteRegDWORD HKCU "${ARP}" "ExplorerMenus" 0
  ${EndIf}
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Relink requires 64-bit Windows." /SD IDOK
    Abort
  ${EndIf}
  SetRegView 64
  StrCpy $INSTDIR "${HOME}"
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $0 != "$INSTDIR"
    IfFileExists "$INSTDIR\*.*" 0 +3
    MessageBox MB_ICONSTOP "An unrelated folder already exists at $INSTDIR. Move it before installing Relink." /SD IDOK
    Abort
  ${EndIf}
  ReadRegDWORD $0 HKCU "${ARP}" "ExplorerMenus"
  ${If} $0 == "0"
    !insertmacro UnselectSection ${Menus}
  ${EndIf}
FunctionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${Program} "Install Relink for this Windows account. You can remove it later in Installed apps."
  !insertmacro MUI_DESCRIPTION_TEXT ${Menus} "Check a file or folder from Explorer. On Windows 11, use Show more options."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
  ${If} $INSTDIR != "${HOME}"
  ${OrIf} $0 != "$INSTDIR"
    Abort
  ${EndIf}
  !insertmacro CheckAppFiles
  ClearErrors
  !include "${REMOVE_LIST}"
  IfErrors 0 +4
    MessageBox MB_ICONSTOP "Close Relink and try uninstalling again." /SD IDOK
    SetErrorLevel 1
    Abort
  !insertmacro ClearMenu "*"
  !insertmacro ClearMenu "Directory"
  Delete "$SMPROGRAMS\Relink.lnk"
  DeleteRegKey HKCU "${ARP}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
