// SimEffectsPad: a VODKA mod (a DLL in the mods folder beside vodka.exe, which VODKA loads into itself) that gives
// GTA VI SimEffects Telemetry's wheel and pedals as a gamepad inside VODKA's own SDL, with no ViGEmBus driver and no
// trip through Windows' device stack. The app writes the pad's state into shared memory; SDL asks this pad for its
// state every time VODKA updates its pads (each millisecond) and gets the latest. The game's rumble on this pad goes
// back the same way. The pad is only plugged in while the app asks for it.
//
// Written for SimEffects Telemetry. The SDL structure and functions are from SDL 3's public header (zlib licence).

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>

#define PAD_VERSION 1
#define MAPPING_NAME L"Local\\SimEffectsTelemetry.GtaPad"
#define MAGIC 0x44504553u   // "SEPD"

// The shared memory (all little-endian, the app's layout in GtaPadLink.cs). The app owns it and writes the first
// part; this mod writes the second.
#pragma pack(push, 1)
typedef struct {
    // ---- the app ----
    volatile uint32_t magic;          // 0
    volatile uint32_t version;        // 4
    volatile uint32_t seq;            // 8   odd while the app writes
    volatile uint32_t active;         // 12  1: plug the pad in
    volatile int64_t app_qpc;         // 16  when the app wrote the state (QPC)
    volatile int16_t axes[6];         // 24  SDL's: left x, left y, right x, right y, left trigger, right trigger
    volatile uint32_t buttons;        // 36  a bit per SDL gamepad button
    // ---- this mod ----
    volatile uint32_t mod_version;    // 40
    volatile uint32_t mod_state;      // 44  0 starting, 1 waiting for SDL, 2 pad plugged in, 3 SDL refused it, 4 idle
    volatile int64_t mod_qpc;         // 48  heartbeat (QPC)
    volatile uint16_t rumble_low;     // 56
    volatile uint16_t rumble_high;    // 58
    volatile uint32_t applied_seq;    // 60
    volatile int64_t applied_qpc;     // 64  when SDL took the latest state
    volatile int64_t applied_from;    // 72  the app_qpc of that state
    volatile uint32_t updates;        // 80  SDL's updates of the pad
    volatile uint32_t mod_pid;        // 84
    // ---- the app ----
    volatile int64_t app_beat;        // 88  the app's heartbeat (QPC), while it wants the pad
} Shared;
#pragma pack(pop)

// ---- SDL 3 (SDL_joystick.h) ----
typedef uint32_t SDL_JoystickID;
typedef struct SDL_Joystick SDL_Joystick;
typedef struct {
    uint32_t version;
    uint16_t type, padding, vendor_id, product_id, naxes, nbuttons, nballs, nhats, ntouchpads, nsensors;
    uint16_t padding2[2];
    uint32_t button_mask, axis_mask;
    const char *name;
    const void *touchpads, *sensors;
    void *userdata;
    void (__cdecl *Update)(void *userdata);
    void (__cdecl *SetPlayerIndex)(void *userdata, int player_index);
    int (__cdecl *Rumble)(void *userdata, uint16_t low, uint16_t high);   // bool in SDL: returned in al
    int (__cdecl *RumbleTriggers)(void *userdata, uint16_t left, uint16_t right);
    int (__cdecl *SetLED)(void *userdata, uint8_t r, uint8_t g, uint8_t b);
    int (__cdecl *SendEffect)(void *userdata, const void *data, int size);
    int (__cdecl *SetSensorsEnabled)(void *userdata, int enabled);
    void (__cdecl *Cleanup)(void *userdata);
} SDL_VirtualJoystickDesc;
_Static_assert(sizeof(SDL_VirtualJoystickDesc) == 136, "SDL_VirtualJoystickDesc is 136 bytes on x64");

#define SDL_INIT_GAMEPAD 0x2000u
#define SDL_JOYSTICK_TYPE_GAMEPAD 1
#define BUTTONS 15   // south, east, west, north, back, guide, start, left stick, right stick, LB, RB, up, down, left, right
#define AXES 6

typedef uint32_t (__cdecl *WasInitFn)(uint32_t);
typedef SDL_JoystickID (__cdecl *AttachFn)(const SDL_VirtualJoystickDesc *);
typedef uint8_t (__cdecl *DetachFn)(SDL_JoystickID);
typedef SDL_Joystick *(__cdecl *OpenFn)(SDL_JoystickID);
typedef void (__cdecl *CloseFn)(SDL_Joystick *);
typedef uint8_t (__cdecl *SetAxisFn)(SDL_Joystick *, int, int16_t);
typedef uint8_t (__cdecl *SetButtonFn)(SDL_Joystick *, int, uint8_t);

static WasInitFn WasInit;
static AttachFn Attach;
static DetachFn Detach;
static OpenFn Open;
static CloseFn Close;
static SetAxisFn SetAxis;
static SetButtonFn SetButton;

static Shared *shared;
static SDL_JoystickID pad_id;
static SDL_Joystick *volatile pad;
static int16_t last_axes[AXES];
static uint32_t last_buttons;
static int fresh;   // nothing sent to the pad yet

static int64_t qpc(void)
{
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return t.QuadPart;
}

static int64_t qpf;

static int app_alive(void)
{
    return shared->magic == MAGIC && shared->version == PAD_VERSION && shared->active
        && qpc() - shared->app_beat < qpf / 2;   // the app's heartbeat in the last half second
}

// SDL asks for the pad's state (VODKA's SDL thread, about every millisecond): the app's latest, when it's whole.
static void __cdecl Update(void *userdata)
{
    (void)userdata;
    SDL_Joystick *j = pad;
    if (!j || !shared) return;
    shared->updates++;
    uint32_t seq = shared->seq;
    if (seq & 1 || seq == shared->applied_seq) return;
    MemoryBarrier();
    int16_t axes[AXES];
    for (int i = 0; i < AXES; i++) axes[i] = shared->axes[i];
    uint32_t buttons = shared->buttons;
    int64_t from = shared->app_qpc;
    MemoryBarrier();
    if (shared->seq != seq) return;   // the app wrote meanwhile: next time
    if (!app_alive()) return;
    for (int i = 0; i < AXES; i++)
        if (fresh || axes[i] != last_axes[i]) SetAxis(j, i, axes[i]);
    for (int i = 0; i < BUTTONS; i++)
        if (fresh || ((buttons ^ last_buttons) >> i & 1)) SetButton(j, i, (uint8_t)(buttons >> i & 1));
    for (int i = 0; i < AXES; i++) last_axes[i] = axes[i];
    last_buttons = buttons;
    fresh = 0;
    shared->applied_from = from;
    shared->applied_qpc = qpc();
    shared->applied_seq = seq;
}

static int __cdecl Rumble(void *userdata, uint16_t low, uint16_t high)
{
    (void)userdata;
    if (shared) { shared->rumble_low = low; shared->rumble_high = high; }
    return 1;
}

static int __cdecl Unsupported2(void *u, uint16_t a, uint16_t b) { (void)u; (void)a; (void)b; return 0; }

static void Plug(void)
{
    SDL_VirtualJoystickDesc d;
    ZeroMemory(&d, sizeof d);
    d.version = sizeof d;
    d.type = SDL_JOYSTICK_TYPE_GAMEPAD;
    d.vendor_id = 0x045E;    // an Xbox 360 pad's ids, so SDL lays it out as one
    d.product_id = 0x028E;
    d.naxes = AXES;
    d.nbuttons = BUTTONS;
    // Every button and axis, so SDL numbers them as its gamepad buttons and axes (it numbers only those in the masks).
    d.button_mask = (1u << BUTTONS) - 1;
    d.axis_mask = (1u << AXES) - 1;
    d.name = "SimEffects Wheel";
    d.Update = Update;
    d.Rumble = Rumble;
    d.RumbleTriggers = Unsupported2;
    SDL_JoystickID id = Attach(&d);
    if (!id) { shared->mod_state = 3; return; }
    SDL_Joystick *j = Open(id);
    if (!j) { Detach(id); shared->mod_state = 3; return; }
    pad_id = id;
    fresh = 1;
    shared->applied_seq = 0;
    pad = j;
    shared->mod_state = 2;
}

static void Unplug(void)
{
    SDL_Joystick *j = pad;
    if (!j) return;
    pad = NULL;
    Close(j);
    Detach(pad_id);
    pad_id = 0;
    shared->rumble_low = shared->rumble_high = 0;
}

static int BindSdl(void)
{
    HMODULE sdl = GetModuleHandleW(L"SDL3.dll");
    if (!sdl) return 0;
    WasInit = (WasInitFn)(void *)GetProcAddress(sdl, "SDL_WasInit");
    Attach = (AttachFn)(void *)GetProcAddress(sdl, "SDL_AttachVirtualJoystick");
    Detach = (DetachFn)(void *)GetProcAddress(sdl, "SDL_DetachVirtualJoystick");
    Open = (OpenFn)(void *)GetProcAddress(sdl, "SDL_OpenJoystick");
    Close = (CloseFn)(void *)GetProcAddress(sdl, "SDL_CloseJoystick");
    SetAxis = (SetAxisFn)(void *)GetProcAddress(sdl, "SDL_SetJoystickVirtualAxis");
    SetButton = (SetButtonFn)(void *)GetProcAddress(sdl, "SDL_SetJoystickVirtualButton");
    return WasInit && Attach && Detach && Open && Close && SetAxis && SetButton;
}

// Waits for the app's shared memory and VODKA's SDL, then plugs the pad in while the app asks for it.
static DWORD WINAPI Run(LPVOID unused)
{
    (void)unused;
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    qpf = f.QuadPart;
    HANDLE map = NULL;
    int sdl = 0;
    for (;;)
    {
        if (!map)
        {
            map = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, MAPPING_NAME);
            if (map) shared = (Shared *)MapViewOfFile(map, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, sizeof(Shared));
            if (map && !shared) { CloseHandle(map); map = NULL; }
            if (!map) { Sleep(1000); continue; }
            shared->mod_version = PAD_VERSION;
            shared->mod_pid = GetCurrentProcessId();
            shared->mod_state = 0;
        }
        shared->mod_qpc = qpc();
        if (!sdl) sdl = BindSdl();
        if (!sdl || !WasInit(SDL_INIT_GAMEPAD))
        {
            shared->mod_state = 1;
            Sleep(100);
            continue;
        }
        if (app_alive())
        {
            if (!pad && shared->mod_state != 3) Plug();
        }
        else
        {
            Unplug();
            if (shared->mod_state != 3 || !shared->active) shared->mod_state = 4;
        }
        Sleep(20);
    }
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(instance);
        HANDLE t = CreateThread(NULL, 0, Run, NULL, 0, NULL);
        if (t) CloseHandle(t);
    }
    return TRUE;
}
