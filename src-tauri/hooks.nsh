; The cat runs from the files being replaced, so he steps aside first and comes back afterwards, switched off if he was.
Var Cat

!macro NSIS_HOOK_PREINSTALL
  StrCpy $Cat 0
  ${If} ${FileExists} "$INSTDIR\CatCursor.exe"
    ExecWait '"$INSTDIR\CatCursor.exe" --stop' $Cat
  ${EndIf}
!macroend

!macro NSIS_HOOK_POSTINSTALL
  ${If} $Cat == 1
    Exec '"$INSTDIR\CatCursor.exe"'
  ${ElseIf} $Cat == 2
    Exec '"$INSTDIR\CatCursor.exe" --paused'
  ${EndIf}
!macroend

!macro NSIS_HOOK_PREUNINSTALL
  ExecWait '"$INSTDIR\CatCursor.exe" --stop' $0
  ${If} $UpdateMode <> 1
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "CatCursor"
  ${EndIf}
!macroend
