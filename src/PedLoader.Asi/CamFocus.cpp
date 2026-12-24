#include "CamFocus.h"

#include <windows.h>
#include <cmath>
#include <algorithm>

#include "Log.h"
#include "natives.h"
#include "types.h"

namespace
{
    Cam g_cam = 0;
    int g_target = 0;

    Vector3 g_position;
    Vector3 g_lookAt;
    bool g_hasState = false;

    float g_bobPhase = 0.0f;
    const float g_fixedAngle = 35.0f;     // three-quarter front view, never moves
    DWORD g_lastTick = 0;

    const float FieldOfView = 38.0f;
    const float BobAmplitude = 0.16f;     // metres of vertical travel
    const float BobSpeed = 0.35f;         // radians per second, very slow
    const float Smoothing = 0.14f;        // fraction of the remaining gap per tick
    const float DefaultPedHeight = 1.85f;
    const float MinDistance = 1.6f;

    /// Approximate the ped's height so framing works for adults, children and animals.
    float PedHeight(uint32_t model)
    {
        if (model != 0)
        {
            Vector3 minimum;
            Vector3 maximum;
            minimum.x = minimum.y = minimum.z = 0.0f;
            maximum = minimum;

            GAMEPLAY::GET_MODEL_DIMENSIONS(static_cast<Hash>(model), &minimum, &maximum);
            float height = maximum.z - minimum.z;
            if (height > 0.35f && height < 6.0f) return height;
        }

        return DefaultPedHeight;
    }

    /// Distance that fits the height into the field of view, with margin for
    /// shoulders and feet.
    float FramingDistance(float height, float scale)
    {
        const float radians = FieldOfView * 3.14159265f / 180.0f;
        float distance = (height * 0.5f) / std::tan(radians * 0.5f);
        distance *= 1.75f;
        distance *= std::max(0.4f, std::min(3.0f, scale));
        return std::max(MinDistance, distance);
    }

    Vector3 Lerp(const Vector3& from, const Vector3& to, float t)
    {
        Vector3 result;
        result.x = from.x + (to.x - from.x) * t;
        result.y = from.y + (to.y - from.y) * t;
        result.z = from.z + (to.z - from.z) * t;
        return result;
    }

    float TickDeltaSeconds()
    {
        DWORD now = GetTickCount();
        DWORD delta = g_lastTick == 0 ? 16 : now - g_lastTick;
        g_lastTick = now;
        if (delta > 250) delta = 250;         // ignore long stalls (alt-tab)
        return delta / 1000.0f;
    }

    void Destroy()
    {
        if (g_cam != 0)
        {
            CAM::SET_CAM_ACTIVE(g_cam, FALSE);
            CAM::DESTROY_CAM(g_cam, TRUE);
            g_cam = 0;
        }
        CAM::RENDER_SCRIPT_CAMS(FALSE, TRUE, 300, TRUE, FALSE);
        g_target = 0;
        g_hasState = false;
        g_bobPhase = 0.0f;
        g_lastTick = 0;
    }
}

namespace CamFocus
{
    bool IsActive() { return g_cam != 0; }

    void FocusOn(int ped, float distanceScale, bool bob)
    {
        if (ped == 0 || !ENTITY::DOES_ENTITY_EXIST(ped)) return;

        if (g_cam == 0)
        {
            g_cam = CAM::CREATE_CAM(const_cast<char*>("DEFAULT_SCRIPTED_CAMERA"), TRUE);
            if (g_cam == 0)
            {
                Log::Warn("Could not create a scripted camera.");
                return;
            }

            CAM::SET_CAM_FOV(g_cam, FieldOfView);
            CAM::SET_CAM_ACTIVE(g_cam, TRUE);
            CAM::RENDER_SCRIPT_CAMS(TRUE, FALSE, 0, TRUE, FALSE);
            g_hasState = false;
            Log::Info("Camera focus started on ped %d (motion %s, zoom %.2f).",
                ped, bob ? "slow bob" : "static", distanceScale);
        }

        if (ped != g_target)
        {
            // Keep the current position so switching peds glides instead of cutting.
            g_target = ped;
            g_bobPhase = 0.0f;
        }

        Tick(ped, distanceScale, bob);
    }

    void Tick(int ped, float distanceScale, bool bob)
    {
        if (g_cam == 0) return;

        if (ped == 0 || !ENTITY::DOES_ENTITY_EXIST(ped))
        {
            Release();
            return;
        }

        if (ENTITY::IS_ENTITY_DEAD(ped) != 0)
        {
            Log::Info("Camera target died; releasing.");
            Release();
            return;
        }

        float delta = TickDeltaSeconds();
        Vector3 target = ENTITY::GET_ENTITY_COORDS(ped, TRUE);

        uint32_t model = 0;
        Hash current = ENTITY::GET_ENTITY_MODEL(ped);
        if (current != 0) model = static_cast<uint32_t>(current);

        float height = PedHeight(model);
        float distance = FramingDistance(height, distanceScale);

        // Static framing, optionally drifting slowly up and down.
        if (bob)
        {
            g_bobPhase += BobSpeed * delta;
            if (g_bobPhase > 6.2831853f) g_bobPhase -= 6.2831853f;
        }

        float bobOffset = bob ? std::sin(g_bobPhase) * BobAmplitude : 0.0f;
        float radians = g_fixedAngle * 3.14159265f / 180.0f;

        Vector3 desiredPosition;
        desiredPosition.x = target.x + std::sin(radians) * distance;
        desiredPosition.y = target.y - std::cos(radians) * distance;
        desiredPosition.z = target.z + height * 0.62f + bobOffset;

        Vector3 desiredLook;
        desiredLook.x = target.x;
        desiredLook.y = target.y;
        desiredLook.z = target.z + height * 0.52f;

        if (!g_hasState)
        {
            g_position = desiredPosition;
            g_lookAt = desiredLook;
            g_hasState = true;
        }
        else
        {
            float blend = 1.0f - std::pow(1.0f - Smoothing, delta * 60.0f);
            blend = std::max(0.02f, std::min(1.0f, blend));
            g_position = Lerp(g_position, desiredPosition, blend);
            g_lookAt = Lerp(g_lookAt, desiredLook, blend);
        }

        CAM::SET_CAM_COORD(g_cam, g_position.x, g_position.y, g_position.z);
        CAM::POINT_CAM_AT_COORD(g_cam, g_lookAt.x, g_lookAt.y, g_lookAt.z);
    }

    void Release()
    {
        if (g_cam == 0) return;
        Log::Info("Camera focus released.");
        Destroy();
    }
}
