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
