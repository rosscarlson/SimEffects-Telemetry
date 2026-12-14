# Third-party notices

`src/GtTelemetry.Core/Azimuth/ForzaPacket.cs` (from Azimuth Telemetry) is a C# port of `src/telemetry/forza_dash.cpp` from
[Pinyon Shift](https://github.com/arcanite24/pinyon-shift), used under this licence:

```
BSD 3-Clause License

Copyright (c) 2026, Pinyon Shift contributors

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

The NFSU2 support (`src/GtTelemetry.Core/Nfsu2/`, `data/nfsu2-web/addresses.json`, `docs/nfsu2/`, `extension/nfsu2/`)
uses addresses, structure layouts and the force feedback effect table from
[nfsu2-web](https://nfsu2.xyz) by th0mk ("Underground 2 Revived", built on NFSU2Recomp), used under this licence:

```
MIT License

Copyright (c) 2026 th0mk
Portions copyright (c) 2026 Talha Müderrisoğlu (the original recompiler and macOS runtime)

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

`src/GtTelemetry.Core/Gta/GtaGame.cs` ports the seat and vehicle lookups (the build 1.0.2.1 addresses, and the walk from
the local player through the game's ECS components to the vehicle and its driver) from `crates/larp-hle/src/vehicle.rs`
in [VODKA](https://github.com/skuza-oss/vodka) by skuza, which is licensed under the GNU General Public License,
version 3 or later (GPL-3.0-or-later).

The virtual Xbox pad uses [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) (MIT) and needs the
[ViGEmBus](https://github.com/nefarius/ViGEmBus) driver installed.

The in-game pad mod (`SimEffectsPad/`) declares SDL 3's virtual joystick structure and calls SDL functions as given in
[SDL](https://github.com/libsdl-org/SDL)'s public header `SDL_joystick.h` (zlib licence); it uses the SDL3.dll that
VODKA ships and includes none of SDL's code.

Ideas, not code: the in-game pad (a VODKA mod adding a virtual gamepad to VODKA's SDL), easing the stick into the
game's deadzone, a counter-steer assist, pedal end points and curves, and steering profiles were suggested by
[Slime Steers](https://github.com/BinnarrZ27/SlimeSteers) (GPL-3.0-or-later). This app's versions were written
separately; none of its code is used.
