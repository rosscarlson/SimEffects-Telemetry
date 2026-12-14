// Checks SimEffectsPad.dll against a real SDL3.dll, as VODKA uses it: SDL's gamepads started, the mod loaded, the
// app's shared memory made here. The pad should appear as a gamepad, take the state written, pass rumble back, and
// go when the app stops asking. Usage: pad_test <folder with SDL3.dll> <SimEffectsPad.dll>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    volatile uint32_t magic, version, seq, active;
    volatile int64_t app_qpc;
    volatile int16_t axes[6];
    volatile uint32_t buttons;
    volatile uint32_t mod_version, mod_state;
    volatile int64_t mod_qpc;
    volatile uint16_t rumble_low, rumble_high;
    volatile uint32_t applied_seq;
    volatile int64_t applied_qpc, applied_from;
    volatile uint32_t updates, mod_pid;
    volatile int64_t app_beat;
} Shared;

typedef uint8_t (__cdecl *InitFn)(uint32_t);
typedef uint8_t (__cdecl *HintFn)(const char *, const char *);
typedef void (__cdecl *VoidFn)(void);
typedef uint32_t *(__cdecl *ListFn)(int *);
typedef void *(__cdecl *OpenFn)(uint32_t);
typedef const char *(__cdecl *NameFn)(uint32_t);
typedef int16_t (__cdecl *AxisFn)(void *, int);
typedef uint8_t (__cdecl *ButtonFn)(void *, int);
typedef uint8_t (__cdecl *RumbleFn)(void *, uint16_t, uint16_t, uint32_t);
typedef void (__cdecl *FreeFn)(void *);

static Shared *sh;
static int failures;

static int64_t qpc(void) { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart; }

static void check(int ok, const char *what)
{
    printf("%s  %s\n", ok ? "ok  " : "FAIL", what);
    if (!ok) failures++;
}

static void write_state(int16_t lx, int16_t rt, uint32_t buttons)
{
    sh->seq++;
    sh->app_qpc = qpc();
    sh->axes[0] = lx; sh->axes[1] = 0; sh->axes[2] = 0; sh->axes[3] = 0;
    sh->axes[4] = -32768; sh->axes[5] = rt;
    sh->buttons = buttons;
    MemoryBarrier();
    sh->seq++;
}

int main(int argc, char **argv)
{
    if (argc < 3) { printf("usage: pad_test <sdl folder> <SimEffectsPad.dll>\n"); return 2; }
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, 4096, L"Local\\SimEffectsTelemetry.GtaPad");
    sh = (Shared *)MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, 4096);
    sh->version = 1; sh->magic = 0x44504553u; sh->active = 1; sh->app_beat = qpc();

    char path[MAX_PATH];
    snprintf(path, sizeof path, "%s\\SDL3.dll", argv[1]);
    HMODULE sdl = LoadLibraryA(path);
    if (!sdl) { printf("no %s\n", path); return 2; }
#define F(T, n) T n = (T)(void *)GetProcAddress(sdl, "SDL_" #n)
    F(HintFn, SetHint); F(InitFn, Init); F(VoidFn, UpdateGamepads); F(ListFn, GetGamepads); F(OpenFn, OpenGamepad);
    F(NameFn, GetGamepadNameForID); F(AxisFn, GetGamepadAxis); F(ButtonFn, GetGamepadButton); F(RumbleFn, RumbleGamepad);
    F(FreeFn, free); F(VoidFn, SetMainReady);
    SetMainReady();
    SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
    check(Init(0x2000), "SDL's gamepads start");
    check(LoadLibraryA(argv[2]) != NULL, "the mod loads");

    void *pad = NULL;
    uint32_t id = 0;
    for (int i = 0; i < 300 && !pad; i++)
    {
        sh->app_beat = qpc();
        UpdateGamepads();
        int n = 0;
        uint32_t *ids = GetGamepads(&n);
        for (int k = 0; k < n; k++)
        {
            const char *name = GetGamepadNameForID(ids[k]);
            if (name && strcmp(name, "SimEffects Wheel") == 0) { id = ids[k]; pad = OpenGamepad(id); }
        }
        free(ids);
        Sleep(10);
    }
    check(pad != NULL, "the pad appears as a gamepad");
    check(sh->mod_state == 2, "the mod says it's plugged in");
    if (!pad) return 1;

    write_state(16000, 32767, 1u << 0 | 1u << 6);
    for (int i = 0; i < 5; i++) { sh->app_beat = qpc(); UpdateGamepads(); Sleep(2); }
    check(GetGamepadAxis(pad, 0) == 16000, "left stick x");
    check(GetGamepadAxis(pad, 5) > 32000, "right trigger full");
    check(GetGamepadAxis(pad, 4) == 0, "left trigger released");
    check(GetGamepadButton(pad, 0), "A (south) down");
    check(GetGamepadButton(pad, 6), "start (menu) down");
    check(!GetGamepadButton(pad, 1), "B up");
    double ms = (sh->applied_qpc - sh->applied_from) * 1000.0;
    LARGE_INTEGER f; QueryPerformanceFrequency(&f);
    printf("      latency %.3f ms\n", ms / f.QuadPart);

    write_state(-32767, -32768, 0);
    for (int i = 0; i < 5; i++) { sh->app_beat = qpc(); UpdateGamepads(); Sleep(2); }
    check(GetGamepadAxis(pad, 0) == -32767, "left stick x full left");
    check(GetGamepadAxis(pad, 5) == 0, "right trigger released");
    check(!GetGamepadButton(pad, 0), "A up");

    check(RumbleGamepad(pad, 0x8000, 0x4000, 1000), "rumble accepted");
    check(sh->rumble_low == 0x8000 && sh->rumble_high == 0x4000, "rumble reaches the app");

    sh->active = 0;
    int gone = 0;
    for (int i = 0; i < 100 && !gone; i++)
    {
        UpdateGamepads();
        int n = 0;
        uint32_t *ids = GetGamepads(&n);
        gone = 1;
        for (int k = 0; k < n; k++) if (ids[k] == id) gone = 0;
        free(ids);
        Sleep(10);
    }
    check(gone, "the pad goes when the app stops asking");

    sh->active = 1;
    int back = 0;
    for (int i = 0; i < 100 && !back; i++)
    {
        sh->app_beat = qpc();
        UpdateGamepads();
        int n = 0;
        uint32_t *ids = GetGamepads(&n);
        for (int k = 0; k < n; k++) { const char *name = GetGamepadNameForID(ids[k]); if (name && !strcmp(name, "SimEffects Wheel")) back = 1; }
        free(ids);
        Sleep(10);
    }
    check(back, "and comes back when asked again");
    printf(failures ? "%d failed\n" : "all passed\n", failures);
    return failures != 0;
}
