#r "../../src/ReN4.Web/bin/Debug/net11.0/ReN4.Core.dll"
#r "../../src/ReN4.Web/bin/Debug/net11.0/ReN4.Web.dll"
open System
open ReN4.Core.Model
open ReN4.Core.Runtime
open ReN4.Web.Live
open ReN4.Web.Editing
let live = LiveState(null)
let status page connection = RuntimeStatus(UserId="demo", ActiveProfileId="demo",ActivePageId=page,Device=DeviceStatus(Connection=connection))
live.SetConnected(true)
live.SetStatus(status "a" DeviceConnection.Connected)
let emit c i = live.Apply(ControlInputEvent(Control=c, Input=i, At=DateTimeOffset.UtcNow))
emit "knobs/1" ControlInput.Down
emit "knobs/2" ControlInput.RotateRight
emit "strip/zones/1" ControlInput.Tap
emit "keys/1,1" ControlInput.Down
emit "keys/1,1" ControlInput.Up
printfn "lit before %A" ([ControlRef.Knob(1); ControlRef.Knob(2);ControlRef.Zone(1);ControlRef.Key(1,1)] |> List.map live.IsLit)
System.Threading.Thread.Sleep(1000)
live.Expire() |> ignore
printfn "lit 1s %A" ([ControlRef.Knob(1); ControlRef.Knob(2);ControlRef.Zone(1);ControlRef.Key(1,1)] |> List.map live.IsLit)

let profile name = Profile(Id="demo",Name=name, Pages=[|Page(Id="inicio")|])
let s = EditorState(profile "base","r1",null)
s.Apply((fun _ -> profile "A"),"name") |> ignore
let sent = s.CaptureForSave()
s.Apply((fun _ -> profile "B"),"name") |> ignore
s.MarkSaved(sent, "r2")
printfn "sent=%s saved=%s current=%s dirty=%b" sent.Profile.Name s.Saved.Name s.Profile.Name s.IsDirty

s.Undo() |> ignore
printfn "undo current=%s dirty=%b" s.Profile.Name s.IsDirty

emit "keys/1,2" ControlInput.Down
live.Apply(StatusChangedEvent(At=DateTimeOffset.UtcNow,Status=status "b" DeviceConnection.Connected))
printfn "page b lit=%b" (live.IsLit(ControlRef.Key(1,2)))
emit "keys/1,2" ControlInput.Down
live.Apply(StatusChangedEvent(At=DateTimeOffset.UtcNow,Status=status "b" DeviceConnection.Disconnected))
printfn "usb off lit=%b showing=%b" (live.IsLit(ControlRef.Key(1,2))) (live.IsShowing("demo",null))
live.SetStatus(status "b" DeviceConnection.Connected)
emit "keys/1,2" ControlInput.Down
live.SetConnected(false)
printfn "ws off lit=%b showing=%b" (live.IsLit(ControlRef.Key(1,2))) (live.IsShowing("demo",null))
