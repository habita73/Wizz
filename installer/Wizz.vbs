Option Explicit
' Launch Wizz with no visible window: runs Start-Wizz.cmd hidden;
' the server starts hidden and the browser opens when it is ready.
Dim sh, fso, dir, cmd
Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
cmd = """" & dir & "\Start-Wizz.cmd"""
sh.CurrentDirectory = dir
sh.Run cmd, 0, False
