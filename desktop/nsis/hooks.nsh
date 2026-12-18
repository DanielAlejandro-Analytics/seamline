; La app se llamaba Seamline y Tauri ata la carpeta de instalación y el registro al nombre:
; sin esto quedarían dos apps instaladas. Se desinstala la vieja en silencio (sus datos viven en
; dev.seamline.desktop, que se comparte, y la casilla de borrar datos queda apagada) y, si iniciaba
; con Windows, la entrada pasa al nombre nuevo.
!macro NSIS_HOOK_PREINSTALL
  ReadRegStr $R2 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Seamline"
  ReadRegStr $R3 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Seamline" "InstallLocation"
  ${If} $R3 != ""
    StrCpy $R3 $R3 -1 1 ; InstallLocation viene entre comillas
  ${Else}
    ; Hay instalaciones sin la entrada de desinstalación: Tauri también guarda la carpeta aquí.
    ReadRegStr $R3 HKCU "Software\Seamline\Seamline" ""
  ${EndIf}
  ${If} $R3 != ""
  ${AndIf} ${FileExists} "$R3\uninstall.exe"
    ExecWait '"$R3\uninstall.exe" /S _?=$R3'
    Delete "$R3\uninstall.exe"
    RMDir "$R3"
    ; El desinstalador de Seamline deja esta clave cuando no tenía entrada de desinstalación.
    DeleteRegKey HKCU "Software\Seamline\Seamline"
    DeleteRegKey /ifempty HKCU "Software\Seamline"
  ${EndIf}
  ${If} $R2 != ""
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Seamline"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "${PRODUCTNAME}" '"$INSTDIR\${MAINBINARYNAME}.exe" --bandeja'
  ${EndIf}
!macroend

; El idioma elegido en el instalador pasa a la app: lo lee de initial.txt la primera vez
; (sin ajustes.json guardados) y entonces no vuelve a preguntarlo. Ver init() en ui/app.js.
!macro NSIS_HOOK_POSTINSTALL
  StrCpy $R0 "es"
  ${If} $LANGUAGE == ${LANG_ENGLISH}
    StrCpy $R0 "en"
  ${ElseIf} $LANGUAGE == ${LANG_PORTUGUESEBR}
    StrCpy $R0 "pt"
  ${ElseIf} $LANGUAGE == ${LANG_GERMAN}
    StrCpy $R0 "de"
  ${ElseIf} $LANGUAGE == ${LANG_RUSSIAN}
    StrCpy $R0 "ru"
  ${ElseIf} $LANGUAGE == ${LANG_SIMPCHINESE}
    StrCpy $R0 "zh"
  ${ElseIf} $LANGUAGE == ${LANG_HINDI}
    StrCpy $R0 "hi"
  ${EndIf}
  ; Solo en la primera instalación: las actualizaciones no deben acumular líneas.
  ${IfNot} ${FileExists} "$LOCALAPPDATA\dev.seamline.desktop\ajustes.json"
  CreateDirectory "$LOCALAPPDATA\dev.seamline.desktop"
  FileOpen $R1 "$LOCALAPPDATA\dev.seamline.desktop\initial.txt" a
  FileSeek $R1 0 END
  FileWrite $R1 "$\r$\nidioma=$R0$\r$\n"
  FileClose $R1
  ${EndIf}
!macroend
