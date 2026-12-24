#pragma once

#include <string>
#include <vector>

struct AnimEntry
{
    std::string Dictionary;
    std::string Clip;
    std::string Label;
};

/// Plays animations on spawned peds. The list comes from
/// <game>\PedLoader\animations.txt (dictionary|clip|label per line) and falls
/// back to a built-in set when that file is missing.
namespace Animations
{
    void Load(const std::wstring& runtimeDirectory);

    const std::vector<AnimEntry>& List();
    bool Empty();

    /// Queues an animation. The dictionary is streamed first, then the task starts.
    void Play(int ped, int index);

    /// Advances dictionary loading and starts a queued animation.
    void Tick();

    /// True while an animation is waiting for its dictionary.
    bool Pending();

    const char* Status();
}
