Option Explicit
' Stop the local Wizz server with no visible window (runs Stop-Wizz.cmd hidden).
Dim sh, fso, dir, cmd
Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
cmd = """" & dir & "\Stop-Wizz.cmd"""
sh.CurrentDirectory = dir
sh.Run cmd, 0, False
