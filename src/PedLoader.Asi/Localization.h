#pragma once

#include <string>

enum class Language
{
    English = 0,
    Arabic = 1,
    Russian = 2,
    Spanish = 3,
    German = 4,
    Portuguese = 5,
    Chinese = 6
};

enum class Str
{
    TabPeds,
    TabSpawned,
    TabSettings,
    TabUpdate,

    Peds,
    Actions,
    Spawn,
    SpawnNaked,
    PlayAs,
    Follower,
    Guard,
    Dismiss,
    Back,

    Search,
    SearchHint,
    NoPeds,
    NoMatch,
    NoSpawned,
    Loading,
    Spawned,
    Failed,
    Timeout,
    NowFollowing,
    NowGuard,
    Dismissed,
    TagFollower,
    TagGuard,
    HintMain,
    HintActions,
    HintSettings,
    HintSpawned,
    NowPlaying,
    NakedNote,

    Distance,
    LookAt,
    DeletePed,
    DeleteAll,
    Deleted,

    Language_,
    AccentColour,
    TextColour,
    ShowHints,
    SaveSettings,
    Saved,
    On,
    Off,
    ChannelRed,
    ChannelGreen,
    ChannelBlue,
    AdjustHint,

    Invincible,
    GiveWeapons,
    PlayAnimation,
    AnimationsTitle,
    CameraZoom,
    CameraMotion,
    MotionStatic,
    MotionBob,
    Dead,
    InvincibleOn,
    InvincibleOff,
    WeaponsGiven,
    AnimPlaying,

    SpawnNakedFollower,
    SpawnNakedGuard,
    SetVoice,
    VoiceTitle,
    BackgroundColour,

    SpawnAtStart,
    ResetColours,
    ColoursReset,
    PreviewHint,

    SpawnBlocked,
    SpawnLimit,
    SpawnUnsafe,
    ModelMissing,
    RemoveClothes,

    Count
};

namespace Localize
{
    Language ParseLanguage(const std::string& value);
    const char* LanguageName(Language language);
    Language NextLanguage(Language language);
    const char* LanguageLabel(Language language);

    void SetLanguage(Language language);
    Language CurrentLanguage();
    bool IsRightToLeft();

    const std::string& Get(Str id);
    const char* ColourName(int index);
    int ColourPresetCount();
    unsigned ColourPreset(int index);
}
