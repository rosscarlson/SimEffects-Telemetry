# GTA VI in VODKA: wheel, pedals and force feedback

[VODKA](https://github.com/skuza-oss/vodka) runs the Xbox Series build of GTA VI on Windows. Nothing here changes VODKA
or the game: the app reads vodka.exe's memory (read-only) and gives VODKA a virtual Xbox pad.

## The game in vodka.exe

VODKA maps the title with `LoadLibraryExW`, so it's a module of vodka.exe named `larp-image-<first 16 hex digits of its BLAKE3>.dll` (`larp-image-b99f876b74d4a77f.dll` for 1.0.2.1; another build is refused). Its globals
are at the module's base plus the RVAs VODKA's own vehicle controls use (`crates/larp-hle/src/vehicle.rs`, build
1.0.2.1, `b99f876b…`). `GtaGame` ports those lookups as they are:

- in play: the frontend, user, menu and system pause flags are 0 and there's a local player (`+0x0ab56e38`);
- the vehicle the player is in: the ped's vehicle component (`0x47`, `+0x898` when bit `0x20` of `+0x10` is set), else
  the alternative one (`0x46`, `+0xda0` when bit 0 of `+0xdb2` is set); the vehicle's entity type (`+0x30`) is 2;
- driving it: the vehicle's seat component's driver seat (`+0x40`) holds a ped reference (`+0x44 + seat × 4`) that
  resolves through the ped pool to the player;
- what it is: the model info (`+0x20`), `eVehicleType` at `+0x1dc` (aircraft: plane, heli, blimp; boats: 9-11).

VODKA logs `vehicle controls: keyboard driving on` when the build matches (with `bindings.ini`). Another build will read
"not in play" or "on foot" throughout.

## The vehicle's motion

The vehicle object holds its rotation and position like a RAGE entity: three rows of four floats (unit vectors at right
angles) then the position. `GtaGame.FindPose` looks for that shape in the object's first 4 KB (16-byte steps, skipping
an identity block) instead of trusting an offset, keeps the offset, and looks again when it stops fitting. The
connection card shows where it was found (`pose at +0x…`), as does `gtt gta info`.

`GtaMotion` works out velocity from successive positions (the game moves the car once a frame; poses are read every
8 ms, so only changed positions count), then acceleration, both smoothed. The rows are taken as RAGE has them (right,
forward, up) but checked against what the car does: up is the row nearest the world's Z, forward the row the car moves
along while the gas is pressed.

## Paused or not

GTA's pause menu doesn't set the pause flags VODKA checks, and the "system pause" flag is set whenever the game's window
isn't in front (the game still runs). So paused is read from the world: every 100 ms the positions of every pose within
8 KB either side of the vehicle (the cars around it) are hashed; no change for 0.4 s is paused. Traffic and AI cars
move while the player waits at a light, so only a really empty street reads as paused. Paused, the wheel keeps only its
light centring spring and telemetry goes quiet.

## Telemetry

Speed, motion and the pedals, with an RPM made up from the speed and throttle (one smooth curve, idle 800, limit 7000,
no shift drops). The gear is always 1, in every packet, so bass shakers' gear-shift effects never fire. The road is
GTA's own rumble on the virtual pad (expansion joints, kerbs, rough ground, crashes): each wheel's surface rumble, and
its suspension working at 15 Hz as far as the rumble goes, for road effects; the wheels turn with the speed.

Impacts (SimHub's impact effects read sudden acceleration) would be flattened by the motion's smoothing, so they're
found apart: the velocity over the last 0.12 s against the 0.12 s before (0.08 s apart), from the positions, a car that
gives no new position for 0.1 s counting as stopped. A change over 6 m/s while the game rumbles (within 0.3 s) is an
impact: a spike of that change over 0.2 s (at most 15 g) on top of the acceleration, dying away over 0.25 s, then none
for 0.5 s. The rumble tells a crash from a stutter, which looks the same in the positions. When driving stops
(paused, a menu, out of the car) three "not driving" packets go out and then nothing, for every game.

## Wheel to pad

`GtaWheel` (the app, one thread, ~250 Hz with a 1 ms timer) reads the wheel and pedals through DirectInput, maps them
with `GtaControls`/`GtaSteering` and sends them on a pad, which VODKA (SDL) merges with the others (each stick the one
pushed furthest, so a real pad still works). GTA's layout in a car: left stick steers, RT gas, LT brake/reverse, A
handbrake, Y in/out, LS horn, RS look behind.

The pad is one of two:

- **In-game pad** (the default): `SimEffectsPad/src/pad.c`, a DLL the app puts in the `mods` folder beside vodka.exe,
  which VODKA loads into itself as it starts. Once VODKA's SDL has started its gamepads, the mod plugs a virtual gamepad
  ("SimEffects Wheel") into that SDL while the app asks for it. The app writes the pad's state into shared memory
  (`Local\SimEffectsTelemetry.GtaPad`, `Input/InGamePad.cs`); SDL calls the mod's update each time VODKA updates its
  pads (every 1 ms) and the mod hands over the latest. No driver, no trip through Windows' device stack. The game's
  rumble on the pad comes back the same way, and the mod records when SDL took each state, so the app shows the delay
  from the wheel read to the game's SDL. The app stops asking (or closes) and the pad goes within half a second.
  `SimEffectsPad/tests/build_test.cmd <VODKA folder>` checks the mod against VODKA's own SDL3.dll.
- **ViGEmBus**: a virtual Xbox 360 pad, as before: used until the mod is running (the first time, GTA needs a restart
  after the mod is installed), when VODKA has no SDL, or with "In-game pad" off.

Steering: full lock is the stick all the way, reached at the "Full lock at" degrees of wheel (lock to lock), shaped by
Response (a power curve). The middle:

- **Centre zone**: wheel within this of the middle (1.5° by default) reads as centred, for a wheel resting a little off.
- **Deadzone fix and Centre ease**: the game ignores a stick near the middle, so past the centre zone the stick starts
  at the deadzone fix (15%). Rather than stepping there, it eases up over Centre ease degrees (a smoothstep), so a fix set
  a little high isn't a jolt; past that it's the plain curve.
- **Counter-steer assist** (`GtaReversal`): the wheel crossing to the other side within 0.25 s of steering the first way
  skips the centre zone and the ease, reaching the deadzone within 0.25°, until the wheel has sat in the middle for
  0.15 s. A quick counter-steer answers at once.

Profiles (Street, Sport, Cruise, Drift) set full lock, response and the middle together; changing any makes it Custom.
Pedals: a deadzone, where each gives full (for a brake not pressed all the way), and a curve.

## Force feedback

`GtaForceModel` makes the forces (DirectInput units, ±10000) and `FfbPlayer` plays them as four effects:

| Effect | From |
|---|---|
| Constant (Cornering) | −(sideways acceleration / 1.2 g), faded in from 1 to 5 m/s. Turning right pushes the wheel left |
| Spring (Centring) | 25% when stopped, up to 100% at 90 km/h |
| Damper | 15% to 30% with speed |
| Sine (Vibration) | the game's rumble on the virtual pad: the big motor at 25 Hz, the small one at ~60 Hz |

Out of the driver's seat (or paused) only the 25% spring and the damper stay. VODKA sends rumble to the first pad, so
our pad should be the only one, or plugged in first, for the game's rumble to reach the wheel.

DirectInput gives a force's direction as where it comes from, so a positive constant force pushes the wheel left; the
model's forces (positive right) are flipped as they're played. A safety catch (`GtaRunaway`) stops the constant force if
it pushes the wheel away from the middle while the wheel runs that way fast, well off centre (hands off, the force the
wrong way round for that wheel): the force stays off until the wheel is back near the middle. GTA's own
Vibration setting at 0 mutes it.

## Not done yet

RPM and gear (telemetry has neither), surface and per-wheel data, collisions as a force (they come through the rumble
only), aircraft.
