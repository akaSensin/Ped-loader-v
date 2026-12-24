#include "Voices.h"

#include <algorithm>
#include <cctype>

#include "Log.h"
#include "natives.h"
#include "types.h"

namespace
{
    const std::vector<VoicePreset> g_male =
    {
        { "",                              "Default (from metadata)" },
        { "male_generic_r2pvg",            "Generic male" },
        { "male_business_r2pvg",           "Business" },
        { "male_hipstervinewood_r2pvg",    "Hipster" },
        { "male_gen_latino_pvg",           "Latino" },
        { "gang_male_latino_r2pvg",        "Latino gang" },
        { "a_m_y_latino_01_r2pvg",         "Young Latino" },
        { "a_m_m_indian_01_r2pvg",         "Indian" },
        { "MALE_GENERICWORKER_R2PVG",      "Worker" },
        { "MALE_GENERICCHEAPWORKER_R2PVG", "Cheap worker" },
        { "MALE_GENERICCHEAPWORKER_LATINO_PVG", "Latino worker" },
        { "MALE_GANG_PVG",                 "Gang" },
        { "MALE_BRAVE_PVG",                "Brave" },
        { "MALE_SECURITY_R2PVG",           "Security" },
        { "a_m_m_salton_01_r2pvg",         "Salton" },
        { "s_m_y_blackops_01_r2pvg",       "Black ops" },
        { "silent_pvg",                    "Silent" }
    };

    const std::vector<VoicePreset> g_female =
    {
        { "",                              "Default (from metadata)" },
        { "female_pvg",                    "Generic female" },
        { "female_hipster_r2pvg",          "Hipster" },
        { "female_youngtourist_r2pvg",     "Young tourist" },
        { "female_indian_r2pvg",           "Indian" },
        { "FEMALE_SouthGroup_R2PVG",       "South side" },
        { "FEMALE_CLUB_R2PVG",             "Club" },
        { "female_golfer_r2pvg",           "Golfer" },
        { "female_stripper_r2pvg",         "Stripper" },
        { "female_tramp_r2pvg",            "Tramp" },
        { "female_oldsoucent_r2pvg",       "Older south" },
        { "GENBIKERFEMALE_R2PVG",          "Biker" },
        { "FEMALE_GENERICCHEAPWORKER_R2PVG", "Cheap worker" },
        { "EXECPA_FEMALE_PVG",             "Executive" },
        { "silent_pvg",                    "Silent" }
    };

    bool SameGroup(const std::string& a, const std::string& b)
    {
        if (a.size() != b.size()) return false;
        for (size_t i = 0; i < a.size(); i++)
        {
            if (std::tolower(static_cast<unsigned char>(a[i])) !=
                std::tolower(static_cast<unsigned char>(b[i]))) return false;
        }
        return true;
    }
}

namespace Voices
{
    const std::vector<VoicePreset>& Male() { return g_male; }
    const std::vector<VoicePreset>& Female() { return g_female; }

    std::string LabelFor(const std::string& group)
    {
        if (group.empty()) return "Default";

        for (const auto& preset : g_male)
        {
            if (SameGroup(preset.Group, group)) return preset.Label;
        }
        for (const auto& preset : g_female)
        {
            if (SameGroup(preset.Group, group)) return preset.Label;
        }

        return group;
    }

    bool IsKnown(const std::string& group)
    {
        if (group.empty()) return true;

        for (const auto& preset : g_male)
        {
            if (SameGroup(preset.Group, group)) return true;
        }
        for (const auto& preset : g_female)
        {
            if (SameGroup(preset.Group, group)) return true;
        }
        return false;
    }

    void Apply(int ped, const std::string& group)
    {
        if (ped == 0 || group.empty()) return;
        if (!ENTITY::DOES_ENTITY_EXIST(ped)) return;

        // SET_AMBIENT_VOICE_NAME takes a voice name, which for these groups is the
        // PedVoiceGroup string itself.
        AUDIO::SET_AMBIENT_VOICE_NAME(ped, const_cast<char*>(group.c_str()));
        Log::Info("Ped %d voice set to '%s'.", ped, group.c_str());
    }

    void Preview(int ped, const std::string& group)
    {
        if (ped == 0 || group.empty()) return;
        if (!ENTITY::DOES_ENTITY_EXIST(ped)) return;

        // Switch the voice first, so a preview always reflects the highlighted
        // entry even if a line is already playing and this one is skipped.
        Apply(ped, group);

        if (AUDIO::IS_AMBIENT_SPEECH_PLAYING(ped)) return;

        // GENERIC_HOWS_IT_GOING exists for every speech bank in the game's
        // speeches data, so it is the safest single line to audition a voice with.
        AUDIO::_PLAY_AMBIENT_SPEECH1(ped, const_cast<char*>("GENERIC_HOWS_IT_GOING"),
            const_cast<char*>("SPEECH_PARAMS_FORCE_NORMAL"));
        Log::Info("Previewing voice '%s' on ped %d.", group.c_str(), ped);
    }
}
