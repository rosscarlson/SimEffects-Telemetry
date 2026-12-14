# Requests

What was asked, word for word, by date.

## 2026-11-02

# Project Brief: Gran Turismo Telemetry

## Locations
- Working directory: C:\Users\ross\OneDrive\Code\Windows\SimEffectsTelemetry
- Visual design guide: C:\Users\ross\OneDrive\Code\Windows\design.md (follow it for all UI)
- PCSX2: G:\Tools\PCSX2
- Game: G:\ROMs\Gran Turismo 4 Spec II v1.10 (patched GT4 Online Public Beta, NTSC-U, SCUS-97436)

Never modify the PCSX2 install or the ROM directly. Back up any PCSX2 config or patch file before changing it.

## Overview
Build a Windows app that adds real-time telemetry output, ultrawide/triple-screen rendering, and live FOV/seat adjustment to emulated Gran Turismo games.
- Phase 1 (now): Gran Turismo 4 Spec II on PCSX2.
- Later: Gran Turismo 5 and Gran Turismo 6 on RPCS3.
- Design the architecture and UI for multiple games from day one. It should also be able to absorb the Forza work Ross already did: telemetry for Forza Horizon 1–3 via the Pinyon Shift recomp, and Forza Motorsport 4 via a helper app for Azimuth.

## Architecture
- Game-agnostic core: telemetry model, UDP output, hotkeys, profiles, UI.
- Per-game adapters, each declaring which features it supports:
  - memory source (PCSX2 PINE, RPCS3 PINE, or a native process)
  - address/struct map
  - camera controls
  - display patches
- Suggested stack is C#/.NET (WPF), matching Ross's other Windows tools. Propose an alternative if there is a strong reason.

## Goal 1: Telemetry
- Read emulated memory through PCSX2's PINE IPC interface. Ross will enable it under Settings > Advanced; use the default slot and make it configurable.
- Poll at about 60 Hz and send UDP to a configurable IP and port.
- Output format: start with a format SimHub already understands natively (e.g. Forza "Data Out" Dash). Keep the format pluggable so a custom format can be added later.
- Fields, in priority order:
  1. RPM, max RPM, speed, gear, throttle, brake, clutch, steering
  2. Lap, lap times, race position, race state (in race, paused, menu)
  3. Velocity, acceleration/g-forces, orientation
  4. Per-wheel suspension travel, wheel slip/rotation, surface type/rumble (for haptics)
- Discovery process:
  - Ross has a save state mid-race and will drive on cue (accelerate, shift, brake, hit kerbs) while you scan memory.
  - Build small scanning/diff tooling as part of the project.
  - Prefer stable struct bases or pointers that survive save-state loads, track changes and car changes.
  - Spec II offsets differ from retail GT4 and other GT4 mods, so don't trust cheat codes made for other versions without verifying them.
  - Document every confirmed address and struct layout in the repo.

## Goal 2: Ultrawide and triples
- Targets: 32:9 at 5120x1440 (center monitor) and 64:9 at 10240x1440 (three 2560x1440 panels).
- Investigate existing community widescreen/FOV pnach patches for Spec II, PCSX2's own aspect-ratio and widescreen settings, and live memory writes through PINE.
- Fix aspect ratio and HUD/menu scaling rather than stretching the image.
- Triples will be one wide camera. Research whether any per-screen angled projection is feasible, but don't block on it.

## Goal 3: Live FOV and seating position
- Keyboard shortcuts that work while the game window has focus. They should adjust FOV and camera position (forward/back, up/down, left/right, possibly pitch) in real time by writing camera values through PINE.
- Show a small on-screen or overlay indicator of current values while adjusting.
- Save values to profiles per game, with per-car profiles if car ID is readable. Load them automatically.
- Base GT4 has no true cockpit view. Find out what camera views Spec II offers, and find the best view to anchor a cockpit-like seat position on.

## UI
- Main window with:
  - game/adapter selector
  - connection status
  - live telemetry readout (for verifying addresses)
  - UDP settings
  - display settings
  - hotkey bindings
  - profiles
- System tray mode with an option to run at startup.
- Show features a game's adapter doesn't support as unavailable rather than hiding them.

## Milestones
1. Connect to PCSX2 over PINE and read/display raw memory; build scanning tools. - work with Ross on this as the first step, the tool you'll code should use audio to tell Ross what he needs to do, if you need to "watch" while he drives. Let him know before you're ready so he can get everything in game for you. Once this step is complete we'll move on to the following, don't code this now it's only for planning:

2. Map and verify the priority 1–2 telemetry fields; get UDP output working; confirm SimHub receives it.
3. Map the camera values; implement live FOV/seat hotkeys and profiles.
4. Get 32:9 and 64:9 rendering working correctly.
5. Map the priority 3–4 telemetry fields (physics and per-wheel data).
6. Prepare the adapter layer for RPCS3 (GT5/GT6) and Forza sources.

If you have questions or need my attention speak to me - otherwise let me know when you have a first version of our memory sampling app.

## 2026-11-02

continue

go ahead and get in game/car now?

I had to stop my wheel isn't setup - I need to bind it

[image 1]My throttle and brake axis are backwards in game - what to change?

I closed it, fix it for me please and tell me when I can relaunch

brake/throttle work now - steering doesn't, can you check that? FFB seems to and the buttons work but the wheel axis seems to not

closed

Great - it's driving just fine with FFB, what are the next steps for you to watch memory? If you're ready for that speak to me and tell me what to step through

ready for gears - as for pedals they are load cell so it's difficult to hold them exactly steady other than at 0 or 100%. And I'm reacting as soon as I hear the prompts, I'm guessing it's just thd delay in processing then getting to my ears.

On track and ready to drive

## 2026-11-03

okay, I'm now on Laguna Seca in a Lotus Esprit vs the Nurburgring in a Ford GT40 - what next? I have the game paused

okay, I saved the game, closed the app, started the app, loaded the save state and will start driving again

let's move on - SimHub is ready and listening on port 8000, can we use the same Forza Horizon format we've been using? If so let's go - I'll leave the game pasued until you tell me we're ready for the next test

continue

looks like we're getting data but we're only getting engine and gears - no impacts, curbs, road-feel, off-road, wheel slip, etc - have we just not done that yet? If you need me to do more driving just tell me

continue

yup, great - all seems to be working with the only issue now that it's not stopping the data when I pause the game so I'm getting a steady buzz from whatever was the state when I paused, if we can fix that great - next let's move on to display as the game is rendering a 16:9 window instead the main PCSX2 window rather than rendering 32:9/16:9 - I'd like this to be an option in the GUI tool that this is going to be built into, in the GT4 profile so it's one of the options that can be set. When you're ready for me to test let me know, closing the app now

continue

put the EXE in Downlaods

you have triples at 48:9 - but mine is actually 64:9 (10240X1440) so can you update?

I understand the issue - 32:9 is fine, unless you're saying you can get the HUD to work properly at 64:9, if you can great then do so otherwise just skip it - I also see "Guided capture" in the app, scanner, etc. - that's not necessary for an end user, right? If that's all unnecessary now let's remove it - at least from GT4 since we have data working now.

suggest a name - I'm thinking SimBinder (as I can get simbinder.com) but since this isn't only going to be for sims.... any other ideas that might be avilable as a domain?

Thanks - I went with GameTether.com - good idea.

Now, let's get back to 32:9, etc  - seems to work great in game but the UI is menus is stretched, assume you cant change taht - if you can add pillarbars great, if not I get it. But now it looks pretty awful, are there things I can see for AA, etc. to make it look much better as I've seen that on Youtube at 4k, etc. We don't need to code that - unless it is a setting for this specific game then it would make sense

I'm sorry - I'm in the wrong session, THIS app is going to be called "SimEffects Telemetry", (GameTether is another app)

I'm testing and suddenly data isn't working - the display is 32:9 so thats great but while I see that PINE is connected and telemetry output is running I'm getting "Waiting for Data" in Simhub with a green light so I think the connection is there just no data flowing. I'm still in game paused but am doing to exit my copy of the app so you can test - let me know what you need

I think you're wrong - I now have no copies running, I start one, start GTTelemetry.exe and it's the same - everything is closed right now, so?

I was driving the whole time you weren't getting any data - does this mean our memory locations have changed? I'm in another different car/track - so should I still drive? What to do next?

I AM NOT DRIVING - I"M WAITING FOR YOU TO TELL ME WHAT TO DO

yup, it's working - have we fixed it for good or do I need to test more?

random question - no code now, just exploring - could we add FFB/telemetry/wheel/pedals/etc to this project: [Release DCport 0.5.4 · qnfn/Driveclub-Port](https://github.com/qnfn/Driveclub-Port/releases/tag/windows-v0.5.4)

give me an updated version of this in Downloads

Going forward we're going to call this "SimEffects Telemetry"

It seems that we have curbs wrong - when I run over a curb I see "Impacts" lighting up and nothing on the Curbs channel - it's possible it's due to the way you detected what I was doing, you told me to drive on curbs but gave me very little time to find them - as remember there aren't all that many curbs so we need to do it like this - when you're ready for me to drive on curbs I'll find one on the left then as soon as I run over it (and I'm ON the curb) I'll pause so you have a point to know where I was on the curb for say 1 second before I paused it, if you think that will work let's do it - tell me when to drive and again it'll take me time to find a curb so either w'll use this pause method or if you have something better let me know.

okay I first paused on the right curb then drove a bit and paused on the left curb last

Working great - now let's move on to FOV and seating position - I've closed SET (SimEffects Telemetry) and the PCXS2 so let me know what you need to get this done

ready - I'm in game sitting on the straight with my foot on the brake to hold the car still and I'm in the interior/cockpit view (definitly want to be able to change things on the hood view too) - tell me what you need next

okay - I switched cameras - what next

continue

unpaused in hood view

1. I have no numpad on my keyboard so do NOT use those keys
2. sounds right
3. give me new exe and commit

remove 48:9 and 64:9 options in the Display drop down - then remove the text below it and the text at the bottom of "Camera". Also where we can set the bindings for each of the seat movements should also be able to be a joystick button, not just a keyboard key(s).

continue

I now have RPCS3 running with Gran Turismo 6 playing right now - FFB/bindings are working now we need to do what we did for GT4, let's start with telemetry and do it like last time, you tell me what to do when - remembering that curbs specifically are really difficult so we should do them where I run over one then pause the game and you look for the pause and read before it. I'm ready when you are, talk to me baby

stopped and paused

41mph in 2nd gear

60 mph in 3rd gear (was braking to that speed as I overshot a bit)

you want me to do them all in order and tell you when I"m done? I do NOT have a clutch pedal nor can I shift right now as the game is set to auto-shifting so I'll just have to get to whatever speed is needed for 4th gear.

Tell me when to start

okay, I sorta did step 2 twice as the first time I didn't see the note about turning the wheel, so I then did that but I was hitting a wall so not really moving - then I ended paused in 4th gear at 90mph

okay did left curb pause, right curb pause, left curb pause, the grass pause

continue

continue

continue

okay drove around a bit and paused on a curb on the right wheels/side

continue

great, now let's move on to seating position and FOV, what do you need? Le'ts use the same bindings block for ALL games so don't store that under the "Game" block but in it's own block as all games will have those bindings - and if one doesn't support them we'll gray them out. I have the game paused but closed SET let me know what you need next

Okay, I'm ready to start - tell me when you're recording

paused in cockpit view now

fully stopped, revs are around 3500 and I'm in cockpit view

I'm on hood now and paused

paused in cockpit view with the car stopped and foot on the brake

running

nope, I cycled back to the cockpit view and no change - if we can't make the seat move what about FOV, that's more important to me anyway but both would be nice, POV is the priority though

the game crashed inside the emulator

so for FOV are we patching RPCS3 (or is that the best method) or adding our own here? Seems the right aswer to to patch it, right? Don't code, just answer

so then would SET have a button to apply that patch for the user? agian only answer, be brief

but you'd be able to "install" it once and it would stick, right?

and likelihood of success? BE BRIEF

I have the game running, check the version only

okay - let's table this for now and move on to data in GT5, I'm going to launch that so we can do the same detection process to find the telemetry as that's most important. Let me know when you're ready to start testing

if you're recording now - stop - the game is still getting setup, I'll tell you when I'm ready for you to start watching

great, in GT5 at Laguna Seca in a Lexus, paused doing 48mph in 2nd gear goin straight with my feet off the pedals, what next

stopped with foot on brake 100% and paused

70mph in 3rd gear and paused

okay I did 1, 2, 3 then I drove a bit, braking and accelerating, then I paused twice on curbs on the right tires then ended paused on a curb on the left tires. When I was at half/full throttle with the wheel turned since I'm on a track I was hitting the wall and off track but I did drive with those inputs.

Next

Continue, but realize that I am now not at the computer. So if you need input from me you need to stop and wait for me to tell you that I've returned and then you can pick back up your work

Continue, but realize that I am now not at the computer. So if you need input from me you need to stop and wait for me to tell you that I've returned and then you can pick back up your work

Continue, but realize that I am now not at the computer. So if you need input from me you need to stop and wait for me to tell you that I've returned and then you can pick back up your work

Continue, but realize that I am now not at the computer. So if you need input from me you need to stop and wait for me to tell you that I've returned and then you can pick back up your work

COntinue - I'm at my computer but not in game - let me know what you need as we got cut off

great - yup, seems to work - now what about 32:9? Look this one up too and make sure there isn't already a solution we can tap into

can this help? [distrobox-gaming/docs/gt5-master-mod.md at master · akitaonrails/distrobox-gaming](https://github.com/akitaonrails/distrobox-gaming/blob/master/docs/gt5-master-mod.md)

you say I'm on 1.04 - can you handle this and download/upgrade for me?

closed

1.05 installed but I had to interven

[image 1]I found the attached, is this what we want? Enable Aspect Ratio I assume? What else?

[image 1] I still can't get it to update - how do I use the files you gave me?

[image 1] can you download those for me too? I'll install but you download (I'm going to move the other files you downloaed BTW)

can you just let the download run and ignore it, not wasting time checking on it again as I see where it's going and can take care of it when it's done. If you CAN do that then proceed - if you must wait or tha'ts a problem stop and alert me.

If you can continue:

Here's a project that we're going to merge into this one so it's all in one app

https://github.com/rosscarlson/Azimuth-Telemetry

we created this specifically for the games that are in Azimuth launcher, which right now is FH2 and FH3 (with a specific version of Azimuth) - we need to pull in the code for the Forza games from here and put them in our wrapper. We then can remove Forza Motorsport 4 and FH1 as we built that into the launchers for the projects so it doesn't make sense to put those here. So when you bring this over it should look exactly the same as it does in AzimuthTelemetry including the wheel controls/bindings. Let's do add the same output and telemetry visuals we have now by merging the two interfaces.

Let me know if you need anything or when you're ready.

You can merge Forza Horizon 2 and 3 - they both use the exact same code and get rid of the "Start Azimuth" checkbox. Remove text "Sends Forza Data Out Packets....." then get rid of the "Probe drive" sectoin completely, that was for testing.  

Let's move the "Start" button (and just say "Start" with the icon) in the upper right of the Game block that is in the upper left with it being a bit smaller to fit. Remove "Per-car profiles" from all but FM4, in fact only show what's planned for GT5 GT6 and remove the rest

now we need to add an auto-update system, let's add a new block in the bottom left that handles that, showing the user when an udpate is avilable and giving them an "Update" button, showing what version they are, what's current and the number of releases behind they are. Let's call this version 0.2 and publish to github - that way once I install (give me an installer) I can test the updater when you push 0.3 - the installer should write to Program Files\SimEffect\Telemetry

## 2026-11-04

Write me a brief I can give to another instance of Claude Code so it can update my website with this project. I want it to be somewhat brief in what the page has, less is more sorta thing, and give some details on how to get each game working with it - I'll flush out the rest of the page myself.

put the text here for me so I can copy/paste

First - I renamed this working directory as SimEffectsTelemetry - so anywhere we had any other name or path please update now

we have somehow broken GT6 - when I launch I get an error that the PS3 game has lilkely crashed and it certainly seems to - your fault? Was working

well it keeps happening and I can't skip anything - but this WAS working as we did a lot of testing, if you can do something to help do as Im' stuck now

okay now I can launch the game but as soon as I get on track I see nothing - the hud works but nothing in my view does regardless of the view I select - so I think something you did while trying to update the seating position may have caused it - either way thoughts?

okay, but what version do we need for 32:9?

no, we found one for "Aspect Ratio"

okay, it's working - but I hvae an issue in both GT5 and GT6, my shifters don't work. I've triple chcked them in RPCS3 under the G27 emulation and it shows them both set and registering under shifters but they don't work in either game. Seems other buttons do so not sure what's up - they work fine in everything else (the paddles) - other than that - and a performance issue I haven't started on yet, I'm getting 32fps but there's a lot of audible static and performance is awful - nothing else big is running. Thoughts

1. I'm a pro-level instrcutor, it is NOT that (I set it to manual)
2. I see no options to change any bindings in game

and I only mean my sequential paddles - look this up online please

great - but now a bigger issue, SimEffects Telemetry is no longer working with 6 (haven't tried 5 yet) - I have it running but it just shows "Not driving" while I am, let me know what you need me to do - I'm going to close my copy of the app, I'm paused in GT6 on track alone right now

continue

do you remember where we were and my last command

I am paused on track with only SimHub open to get the data from you/our app - let's go

yup, that fixed it - so does that mean we can only support specific versions of the game

okay, so in short we need to get me on the latest version of the game right? Since I had trouble earlier how far should I go now? Try half the updates, see if it works and find where it breaks?

I want 2 things - share with others and 32:9 - in that order - I'm updating now as I have them all downloaded. I'll try to see where it breaks - but can you look up the black/no track issue I had with 2.11?

okay I'm now stuck in a loop - the game crashed during the updates now I get an error that the update can't install and it reboots - and over and over - I tried updating to 116 (I was on 115) but that didn't help - so I guess put me back to stock

should I do 5 at a time, launch game and check or just all at once?

suddenly Alt-Enter won't make RPCS3 go to non-full screen, I see the cursor again and I can alt tab but if I click back on the game it's still actually fullscreen and goes back to fullscreen - am I missing some setting? I have the game running but it sure seems like it's died again as it's just frozen doing the update

great, put me back to stock, I'll update to 1.05, we'll support that and then if that works you can start on 32:9 support

okay, I have the game playing again and will go get on track after I send this message, I do NOT have telemetry open, do what you need, goal is to test it, confirm it, then move on to 32:9

okay, let's fix the version we have published then an update as 0.3

great, thanks working - next up is 32:9 - what do you need from me? I'm in game paused - I also want to add 21:9 since that's so popular but we'll stop with those 3 - if we can add this to the app so others can "apply" it to their game that's the goal, if not let me know

sorry, I stopped you to compact first....

Here's what I asked of you before I stopped you:

great, thanks working - next up is 32:9 - what do you need from me? I'm in game paused - I also want to add 21:9 since that's so popular but we'll stop with those 3 - if we can add this to the app so others can "apply" it to their game that's the goal, if not let me know

okay, in car, on the hood view, not paused, not touching controls

I saw something change very quickly

no, no you haven't - unless I need to restart. When I go fullscreen, which I am now, it only renders the center 16:9, now squished - should I restart or?

I'm on track, not paused, holding the brake to hold the car still

well it sorta worked - the HUD is correct and it's filling my 32:9 monitor but there's a HORRIBLE strobing/flashing/flickering - like once every 1-2 seconds or so, it's like the screen blanks then comes back, etc. - unplayable obviously - thoughts

where are you fixing this, our app or RCPS3?

working great now - no flicker. I've closed my copy of SET and RPCS3

did you update my local EXE in program files?

just publish as 0.3.1 and I'll use the auto-updater, I have confidence you got it right ;-)

looks great - okay, now what about 32:9 / 21:9 for GT5? I closed SET but have RPCS3 running but not in game, where should I be?

okay, I'm in GT5 but it is only in 16:9 mode, can we put a button in our app for me/users to make it easy to switch on 32:9 / 21:9? I'm paused on track in 16:9 mode windowed

if we set for stretch will that break GT6? Other games? Is that per-game or per-the emulator?

great, 32:9 is working but guess what, telemetry isn't - I think when we started we swapped from 1.05 to 1.06 and you updated the memory location - since we're supporting 1.05 now only we need to fix that as I'm getting no data, says "Not driving: paused, menur or loading"

going to stat driving now, just driving the track but the car is in auto mode so I can't shift, it will be doing it, here I go

yup, fixed - okay, let's publish as 0.4 or whatever is next - then next we'll work on FOV/seat position but that'll be tomorrow, time for dinner so make sure you can pick that back up tomorrow

Remove the "Available" "PLanned" section in the Game block

Remove text "Through RPCS3's Aspect Ratio...."

Under the selected game in that block let's remove that text - the only thing it should do is check the version of the game from RPCS3 and show an error if it's the wrong version.

Change "Game profile" to "NAMEHERE Profile" where NAMEHERE is the name selected in the upper dropdown

In Pine isn't connected we need to show that as an error in the Game block and tell them they need to enable it (don't bother telling how, just that it needs to be enabled)

publish as 0.5 when ready

continue

dinner was quick, and yummie - so let's get back to work, I'd like to get FOV and seat position working next, do you think one is an easier win over the other? If so let's start with that one - if they are equal let's start with GT6. I am not in game and RPCS3 and SET are both closed - let me know what you need

okay, interior view, hands off and sitting still against a wall so it will stay still - tell me what you need from me next

there are only 4 - far chase, bumper, interior, hood and cycle, I'm in the "hood" view now

back to interior

no, looks the same

nope, all exactly the same

nope, no change

I was on cockpit, next is hood then far chase - that's what I"m on now, still no change

done

okay, the hood view has changed and is MUCH wider now - but the other 3 did not change, when I cycle this stays the others are still normal

there now

yes, it just changed and jumped

it wasn't huge but I think out further

very much so - I can't see the car/hood at all anymore

no no, this is GOOOD - you're getting it right!

no no diff

yes, very much so - WAY over

no diff

the hood one looks different as stock I can usually see part of the nose of the car and I can't - but the others are a no - we're done for now, write out some notes so we can pick up here tomorrow in a new session

[image 1] see this visual issue with FH2&3 (we need change that to "Foza - Azimuth") then fix this visual issue where things are rendering on top of each other, then publish as 0.5.1

## 2026-11-09

We're going to add support for a new game, Need for Speed Underground 2 that is playbale in a browser here: [Underground 2 Revived](https://nfsu2.xyz/) - the game works with my wheel/pedals as input but no FFB so we're going to build a browser extension and add the code necessary here so they can work together to enable FFB, using the game's native FFB (not something we figure out) and the data for telemetry output.  Here is the brief you wrote:

---

# Brief: Need for Speed: Underground 2 (browser, nfsu2.xyz): FFB and telemetry in SimEffects Telemetry
# Locations
- Repo: rosscarlson/SimEffects-Telemetry (working copy: C:\Users\ross\OneDrive\Code\Windows\SimEffectsTelemetry)
- Visual design guide: C:\Users\ross\OneDrive\Code\Windows\design.md (follow it for all UI)
- Game: https://nfsu2.xyz in Google Chrome (Underground 2 Revived, th0mk), played online on its **public** servers
- Reference source (read-only, MIT, archived 9 Nov 2026): https://github.com/th0mk/nfsu2-web. nfsu2.xyz now runs a newer private build of it, so treat the archive as a map, not a guarantee.
- Rig: Fanatec CSL DD base, SimJack Pro pedals (separate USB), SimHub 9.11.x
# Overview
Add NFSU2 (browser) to SimEffects Telemetry as a new game, alongside GT4/5/6 and FH2/3:
1. **Force feedback:** the game's own DirectInput wheel effects (spring, constant force, damper, periodic) played 1:1 on the CSL DD. Not rumble, and not FFB rebuilt from telemetry.
2. **Telemetry:** Forza Data Out over UDP to SimHub through the existing `TelemetryFrame` → `ForzaDataOut` → `TelemetryStreamer` path.
3. **It must work on nfsu2.xyz's public servers.** No self-hosted or forked build of the game. Nothing may change what the page sends to the game server.
# How it works
A browser can't drive a wheel motor or send UDP, so this has two halves:
- **A Chrome extension** (new, in this repo under `extension/nfsu2/`) runs inside nfsu2.xyz. It gets hold of the game's WebAssembly memory, makes the game believe the wheel can do force feedback, and talks to the app over `ws://127.0.0.1:<port>`.
- **SimEffects Telemetry** gets a new memory source (the WebSocket bridge), a new adapter, an FFB player on Vortice.DirectInput (already a dependency) and a Telemetry reader, the same way the Azimuth games are structured.
```
nfsu2.xyz page (Chrome)                          SimEffects Telemetry (WPF)
  game wasm + shared memory                        Core/Browser/BrowserBridge   (WebSocket server, 127.0.0.1)
  extension (MAIN world)  ── ws://127.0.0.1 ──►      ├─ BrowserMemorySource : IMemorySource (reads on request)
    • captures WebAssembly.Memory                    ├─ Nfsu2Reader : ITelemetrySource → ForzaDataOut → UDP → SimHub
    • spoofs wheel FFB capability                    └─ FfbPlayer (Vortice.DirectInput) → CSL DD
    • streams FFB effect events
    • answers memory read requests
```
# What's already known (from reading th0mk/nfsu2-web)
# The game's FFB is already intercepted, just never reaches a wheel
- `runtime/dinput_pad.c` reimplements DirectInput, including `CreateEffect`, `EnumEffects`, `GetEffectInfo`, `SendForceFeedbackCommand` on the device and `SetParameters`, `Start`, `Stop`, `Unload` on `IDirectInputEffect`.
- The game creates **spring, constant force, damper, square, sine, triangle and sawtooth** effects (code at 0x5c9150 … 0x5ca072), designed for a wheel (driving device type 0x16).
- The page already offers the Fanatec to the game as a **driving device** (`web/src/input/wheel.ts`; Fanatec bases are a known model), so steering uses the game's wheel path. Ross confirmed the wheel and (after reordering devices) the SimJack pedals bind and drive.
- **The gate:** FFB is only reported to the game when the page sets mailbox word `IM_PAD_RUMBLE = 1`, which happens only if the Gamepad API controller has a `vibrationActuator`. A Fanatec in Chrome has none, so the game never creates its wheel effects. Ross confirmed: rumble on, no FFB.
- When FFB is on, effects are held in a C static `Eff g_eff[64]` and **downmixed every frame to two rumble levels** (`ff_mix()` → `IM_RUMBLE_STRONG/WEAK`). Springs, dampers, inertia and friction are dropped.
- `eff_set()` stores kind, duration, gain, start delay, magnitude, offset, period and envelope. It does **not** store direction (`DIEFFECT` +0x1C `cAxes`, +0x20 `rgdwAxes`, +0x24 `rglDirection`) or **condition** params (`DICONDITION`: offset, ± coefficients, saturation, deadband).
# Telemetry addresses
In the wasm build, guest addresses **are** wasm linear-memory offsets (`runtime/cpu.h`: `g_mem` is 0 under wasm), so these can be read straight from the page's `WebAssembly.Memory` (a SharedArrayBuffer):
| What | Address / offset | Notes |
| --- | --- | --- |
| Game state | 0x008654A4 | 3 front end, 4/5 loading, 6 in the world |
| World step | 0x00865154 | float s, 0 while paused: send "not driving" |
| Player table | 0x00D00000 (wasm build) | [+0] = Player 1; Player +4 = car. A runtime relocation, so verify on the live build |
| Velocity | car +0x70/+0x74/+0x78 | float m/s, world space |
| Forward speed | car +0x42C | float m/s |
| Speed | car +0x430 | float m/s |
| Gear | car +0x434 | 0 reverse, 1 neutral, 2 first … (Forza: 0 R, 1–n) |
| RPM | car +0x440 | float |
| Nitrous | car +0x454 | 4 dwords (runtime/drift.c) |
| Physics object | car +0x34 | +0x38..+0x44 its wheels (runtime/drift.c) |
| Ride info | car +0x10 |  |

Still to find (with the app's scanner over the bridge): position, orientation, accelerations, angular velocity, throttle/brake/steer as the car sees them, max RPM, per-wheel slip and suspension, lap/race position. Useful references: `runtime/game.h`, `drift.c`, `whine.c`, `dyno.c`, `tunegraph.c`.
# Goal 1: The extension
`extension/nfsu2/` (Manifest V3, Chrome), matched to `https://nfsu2.xyz/*`:
- Content script in the **MAIN world at `document_start`**, wrapping `WebAssembly.instantiate`, `instantiateStreaming`, `WebAssembly.Memory` and `Worker` so it captures the game's shared memory, including from the game's workers.
- **FFB capability:** wrap `navigator.getGamepads()` so the Fanatec's `Gamepad` reports a `vibrationActuator`, so the page sets `IM_PAD_RUMBLE = 1` and the game creates its wheel effects. The actuator's `playEffect` is a no-op (the app plays the real effects).
- **Effect capture:** Phase 0 decides how. In order of preference:
1. Read the game's **own** `DIEFFECT`/`DICONDITION` structs in guest memory, if the game keeps them in persistent memory (find from 0x5c9150 … 0x5ca072), watching for changes each frame. Full fidelity, and independent of the private build's C code.
2. Locate `g_eff[64]` in wasm memory by signature (64 × fixed-size entries, `kind` 0x20–0x2B, `obj` pointers) and read it each frame. Loses direction and condition params, so it's a fallback only.
- **Memory reads:** answer the app's `read(address, length)` requests from the captured buffer, so the app's scanner, watch list and telemetry reader work as they do for PCSX2 and Azimuth.
- Reconnects to the app automatically; does nothing (and logs nothing to the server) when the app isn't running.
- Never writes to game memory, never touches the page's network traffic. Read-only apart from the capability spoof.
Protocol: a small versioned JSON or binary message set (hello/version, memory read request/response, effect create/params/start/stop/unload/gain/command events, page state). Document it in `docs/nfsu2/bridge.md`.
# Goal 2: The app
Fit the existing patterns (`docs/architecture.md`):
- `MemorySourceKind.Browser` and `BrowserMemorySource : IMemorySource` over the WebSocket bridge (`Core/Browser/BrowserBridge.cs`, listening on 127.0.0.1 only).
- `AdapterCatalog.Nfsu2Web`: Id `nfsu2-web`, Name "Need for Speed: Underground 2", Platform "Browser (nfsu2.xyz)", Features: Telemetry Available, MemoryAccess Available, **new `Feature.ForceFeedback`** Available; Camera and Display Unavailable. Add `ForceFeedback` to `FeatureName()`; FH2/FH3 entries can show their existing Azimuth FFB under it.
- `Core/Nfsu2/Nfsu2Reader.cs : ITelemetrySource` producing `TelemetryFrame`s from the addresses above; data map in `data/nfsu2-web/addresses.json`.
- `FfbPlayer` (App/Input or a new App/Ffb folder): opens the wheel with Vortice.DirectInput, recreates each game effect 1:1 (same effect GUID type, duration, gain, envelope, direction, type-specific and condition params) and forwards start/stop/set/unload/gain/pause/reset. Uses the wheel already chosen in the Controls tab. Exclusive background acquire for FFB.
- FFB strength slider, per-effect-type gain (spring, damper, constant, periodic), and a live effect list (what's playing, magnitude) on the game's card.
- Stops all effects instantly when the bridge drops, the page pauses (world step 0), or the app closes.
- The Telemetry tab, start/stop hotkey and UDP settings stay shared as they are now.
- Add the game to the README status table and docs.
# Phase 0: findings before building (go/no-go)
1. Extension skeleton that captures the memory and spoofs the wheel's `vibrationActuator`; log every value it sees at the effect structs.
2. Confirm, on the live nfsu2.xyz build, that with the spoof the game creates its wheel effects (spring, constant, damper …), not just a pad's single sine/square.
3. Disassemble 0x5c9150 … 0x5ca072 (the archive's `tools/disasm.py`, against Ross's v1.2 `SPEED2.EXE`) to see whether the game keeps its `DIEFFECT`/`DICONDITION` structs in persistent memory, and where.
4. Record how left/right is encoded (signed magnitude vs `rglDirection`), the spring/damper values and how they change with speed, and the update rate.
5. Confirm Chrome still reads the CSL DD's axes while SimEffects holds it in DirectInput for FFB.
6. Confirm the player table and car offsets on the live build.
Write the results to `docs/nfsu2/FINDINGS.md` (same style as `docs/azimuth/FINDINGS.md`) with a go/no-go for each FFB capture option before Phase 1.
# Milestones
1. Phase 0 findings (above).
2. Telemetry: bridge, memory source, adapter, reader with the known fields, UDP to SimHub.
3. FFB: effect capture in the extension, `FfbPlayer` in the app, settings on the game card.
4. More telemetry fields found with the scanner over the bridge (motion, slip, suspension, race data).
5. Packaging: extension loadable unpacked from the install folder (installer copies it; a button on the game card opens `chrome://extensions` with instructions), version check between extension and app.
# Rules
- **Public-server safe:** never write game memory, never alter or add network traffic to nfsu2.xyz. If something needs a write, stop and ask.
- Never commit game code, game data or memory dumps.
- Keep th0mk's and NFSU2Recomp's MIT notices for anything taken from the archive, in `THIRD-PARTY-NOTICES.md`.
- Log the request in `REQUESTS.md` as with earlier briefs.
- Ross prefers complete file contents over snippets, and each shell command in its own code block.

okay, I'm in game and will start driving after I send this and do what you want - if you need something specific speak to me as I have that enabled

I'm in a race on a walled track, I can only do so much

let's go baby

you'll need to pause, I need 10+ minutes

okay - I"m back now and ready to test again - I'm back in the car in a race, remember it's a tight street track so there's only so much I can do as there are walls everywhere - so speak to me and tell me what to do

been turning left for a while now

are you stuck? what am I supposed to be doing?

FFB is the PRIORITY - so let's move on, but again you have to remember it takes me time to do what you say and I'm in a race with other cars on a walled track, not some big open map. - I have the game paused, in a race so let's go then I'll test Simhub

I cut you off - I'm back now and would like to work on this again - I'm in game on track and again I'm on a very tight track with walls and other cars with short straights - talk to me and tell me what to do

there were errors about no wheel with force plugged in - and before it defaulted to the vJoy device and when selecting one of the Fanatec wheels the app might have crashed

the FFB was light due to 30% but IT WORKED

Holy shit - it works - I would like to be able to turn up the strength to 150% so let's make that scale higher but yeah, damn, it works - so let's update SET to 0.6 but with these changes:

- remove the check box "say "telemetetry on/off" when it's used - from ALL profiles if it's there

Then after that my big question is how do we properly deploy the browser extension? Also I assume the project maintanter could add whatever we need into the project so that extension isn't required, correct? If correct later (NOT NOW) we'll craft a message to them.

For now publish and let's discuss browser

you fucked up the formatting and wrote me a fucking book - questions, and answer BRIEFLY

- Can the maintainer make changes so that our extenoin isn't necessary?
- if yes then I want to go a simple way for testing, include the extension in the app and if possible a button to either do it for them or open a window to give them details

So?

is it possible to drop that file in Downloads rather than the profile or is that a security issue? If you can do - either way publish as 0.6.1

## 2026-12-13

You're inthe working directory for this project: https://github.com/skuza-oss/vodka (though I may be 1 build behind - feel free to update) - I'd like to add wheel and pedal support like we've done for other projects, in fact adding that support to our existing project: https://github.com/rosscarlson/SimEffects-Telemetry

Goal - to drive GTA with my wheel and pedals with some kind of FFB from the game. Let's see what you can do for a first pass and let me know how to test when you're ready or what more you need from me to complete this.

to be clear - the plan is to play with my other gamepad and/or keyboard/mouse then when I get in a car grab my wheel and drive, then when I get out go back to my controller/KBM - can I do that with what you've built already?

okay, so I should test like this:

- Connect xbox controller
- launch G:\Games\GTAVI\SimEffects-GTA-test\SimEffectsTelemetry.exe and verify settings and start
- launch the app with the vodka-launcher.exe as nomral
- Get in game, get into a car
- Grab my wheel and I should be off to the races...

Missing?

you haven't added Simhub telemetry yet, right? Just answer

so when I test if I press the left one/arrow the wheel pulls to the right - that seems backwards but perhaps that's how you're building the FFB? The wheel does turn properly in the UI

so I don't need to worry about anything in the vodka launcher, right? Just start the game as normal?

so we're not changing the launcher/vodka at all, just "plugging in" right?

okay, in game and my wheel/pedals do in fact work but Pine isn't connecting so I have no FFB, etc.

I didn't know you needed me - I've enabled voice so when you're ready I'm in game now and in a car driving but to do that I have SE Telemetry, the build you gave me, running - is that right? If so tell me when to start driving and what to do, I have voice enabled so you can speak to me

well it does now - but when yoyu asked no, as you never told me (via speach) to start driving - when I hit enter on this I'm going to start driving and yes, when I do my wheel/pedals work. Here I go - speak to me if you need me, that is enabled

okay it's all connecting/working but the only channel that's getting data is GEAR and I'm feeling a fairly consistent THUD from it, not really when the car is changing gears as I have no control over that nor can I really tell audibly that it's shifting. I'm getting some kind of FFB but it's not great and more importantly it's very "loose" is the best way - if I set my wheel to 360 degree it's really tight, since it doesn't match but at 900 degrees it's just sloppy back and forth with no real center feel, nothing that naturally pulls you back to center like a car would. Just put the new exe in my Downloads directory when you're ready

the same thud is happening every few seconds - and again I see it on the GEAR channel in my Shaker app and as gear shifts make no sense in this let's just turn that channel off completely as the engine is working pretty well, I can't evulate the rest given how bad that thud is - also when I pause the gmae the "engine" channel is sending something so my rig starts shaking itself apart it's so loud/low, etc. - so when the user pauses we should send NOHTING - that should be true of ALL games. new build in Downloads when reayd

okay, it's working pretty well but when I steer and turn side to side, more than small corrections actually turning, the camera doesn't follow for a moment which is awful, is there any setting or way to get the camera to stay locked to the cars movement and/or can you move the camera with the wheel? Like the user sets the camera center then you move it based on that position based on how much they turn? If we can lock it that's the best as this is borderline unusable

Testing that =- but I STILL see something coming trhough on the GEAR SHIFT channel that's making that thud jus tlike I've descirbed to you SEVERAL times now - send NOTHING ON THAT CHANNEL we'll NEVER shift a gear in this game. Update and let me know when ready

the thud I described - I'm feeling something like it, but I think different, when driving on the highway and I think they've modeled the expansion joints in the road - and while I'm feeling that in my wheel I'm NOT feeling it in the data as the ONLY thing we're getting is engine is seems.

better and better - we're not getting anything for "Impacts" channel so it I hit something solid in the gameworld with my car, like a wall, I do get some feedback but not on that channel, now I don't want to just mirror everything there but is there a way to get that?

is it possible to have a keybind that would lock the camera in a specific position? So I get in car, set it where I want it, hit this key and BLAM, it's locked to that view andwon't cahnge until I press the button again or get out? If yes make that button ctrl+shift+i

let's update SET to 0.7 (I think that's next, what'ever the next minor version is) and release.

you dropped a Chrome extension in my Downloads folder during testing, that isn't necessare for this, right???

have a look at this project and see if there is anything we can learn from it - don't code, just let me know your thoughts (but summarize them) [BinnarrZ27/SlimeSteers](https://github.com/BinnarrZ27/SlimeSteers)

it's unclear #2 - would that only affect the way we integrate with this game or ALL games given we support a bunch? If only this game great, go for it - for evertyhing, especially #3 and 6. Don't reuse the code, just the ideas so its clean room/etc. - order is fine, let me know when I can test and drop an exe in Downloads

when you're not driving - if you;r'e out of the car, etc. - we need to release control of the wheel or otherwise stop it from spinning - I'm in a cut scene after driving (meaing the cutscene started while I was driving) and my wheel is just very slowly turning left - if I let that keep going it'll spin 360 and I won't notice and the wheel is completely wrong - so when we're not moving the wheel shouldn't move either - update download with new test when ready

I saw a note about a deadzone or center issue - and I feel that, when I move the wheel I see nothing happen with the in-game in-car wheel until I get a bit off center (really hard to say how far but not much) so this dead area I think is making things feel very sloppy. If you can change this drop new exe in downloads when ready
