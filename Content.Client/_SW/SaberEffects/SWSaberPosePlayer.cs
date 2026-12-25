using System.Numerics;
using Content.Shared._SW.SaberEffects;

namespace Content.Client._SW.SaberEffects;

internal readonly record struct SWSaberPose(Vector2 Grip, Angle Blade, float Trail);

/// <summary>Time-based presentation only; the server remains responsible for combat.</summary>
internal sealed class SWSaberPosePlayer
{
    private SWSaberPose _pose;
    private SWSaberPose _origin;
    private SWSaberPose _impactOrigin;
    private bool _initialized;
    private TimeSpan _lastSample;
    private TimeSpan _attackAt = TimeSpan.MinValue;
    private TimeSpan _lastAttack = TimeSpan.MinValue;
    private TimeSpan _impactAt = TimeSpan.MinValue;
    private Angle _attackAim;
    private Angle _impactToward;
    private bool _heavy;
    private bool _parried;
    private int _sequence = -1;
    private float _guard;

    public void Attack(Angle aim, bool heavy, TimeSpan now)
    {
        _sequence = _lastAttack != TimeSpan.MinValue && now >= _lastAttack && (now - _lastAttack).TotalSeconds < 2.2 ? (_sequence + 1) % 3 : 0;
        _lastAttack = now;
        _origin = _pose;
        _attackAim = aim;
        _heavy = heavy;
        _attackAt = now;
    }

    public void Impact(Angle toward, bool parried, TimeSpan now)
    {
        _impactOrigin = _pose;
        _impactToward = toward;
        _parried = parried;
        _impactAt = now;
    }

    public SWSaberPose Sample(Angle facing, bool leftHand, bool guard, bool dual, SWSaberForm form, TimeSpan now)
    {
        var dt = _initialized ? MathF.Max((float)(now - _lastSample).TotalSeconds, 0f) : 0f;
        _lastSample = now;
        _guard += ((guard ? 1f : 0f) - _guard) * (1f - MathF.Exp(-dt * 10f));
        var forward = facing.ToWorldVec();
        // Right hand is clockwise from facing (down on screen when facing east).
        var hand = leftHand ? -1f : 1f;
        var side = new Vector2(forward.Y, -forward.X) * hand;
        var sway = (float)Math.Sin(now.TotalSeconds * 2.1) * 0.035f;
        var stanceAngle = form == SWSaberForm.Power ? -0.78f : form == SWSaberForm.Swift ? 0.68f : 0.18f;
        var stanceForward = form == SWSaberForm.Power ? 0.04f : form == SWSaberForm.Swift ? 0.18f : 0.11f;
        var stanceSide = form == SWSaberForm.Power ? 0.25f : form == SWSaberForm.Swift ? 0.16f : 0.22f;
        var rest = new SWSaberPose(forward * stanceForward + side * stanceSide,
            facing + new Angle(hand * (stanceAngle + sway)), 0f);
        // Diagonal guard crosses the front of the body and breathes gently in place.
        var guardPose = new SWSaberPose(forward * 0.19f + side * 0.045f,
            facing + new Angle(hand * (1.15f + sway * 1.2f)), 0f);
        var idle = Mix(rest, guardPose, _guard);
        if (!_initialized)
        {
            _initialized = true;
            _pose = idle;
            _origin = idle;
            _impactOrigin = idle;
        }

        var attackAge = _attackAt == TimeSpan.MinValue ? -1f : (float)(now - _attackAt).TotalSeconds;
        var impactAge = _impactAt == TimeSpan.MinValue ? -1f : (float)(now - _impactAt).TotalSeconds;
        // A block belongs to the concurrent attack even if its network event arrives first.
        var blockedAttack = _parried && _impactAt != TimeSpan.MinValue && _attackAt != TimeSpan.MinValue &&
                            _impactAt >= _attackAt - TimeSpan.FromSeconds(0.06);
        SWSaberPose target;
        if (_parried && impactAge >= 0f && impactAge < 0.32f)
        {
            var direction = _impactToward.ToWorldVec();
            var contact = new SWSaberPose(direction * 0.20f + side * 0.06f,
                _impactToward + new Angle(hand * 0.65f), 0.75f);
            var recoil = new SWSaberPose(contact.Grip - direction * 0.12f,
                contact.Blade + new Angle(hand * 0.32f), 0.55f);
            target = impactAge < 0.06f ? Mix(_impactOrigin, contact, Smooth(impactAge / 0.06f)) :
                impactAge < 0.15f ? Mix(contact, recoil, Smooth((impactAge - 0.06f) / 0.09f)) :
                Mix(recoil, idle, Smooth((impactAge - 0.15f) / 0.17f));
        }
        else if (!blockedAttack && attackAge >= 0f && attackAge < 0.58f)
        {
            var sign = (_sequence == 1 ? -1f : 1f) * hand;
            var thrust = form == SWSaberForm.Swift ? _sequence != 1 : form == SWSaberForm.Duel && _sequence == 2;
            var power = form == SWSaberForm.Power;
            var aim = _attackAim.ToWorldVec();
            var lateral = new Vector2(aim.Y, -aim.X);
            var windAngle = thrust ? 0.30f : dual ? 1.35f : power ? 1.18f : form == SWSaberForm.Swift ? 0.55f : 0.86f;
            var cutAngle = thrust ? (_sequence == 2 ? 0.14f : -0.10f) : dual ? -1.30f : power ? -1.05f : form == SWSaberForm.Swift ? -0.48f : -0.75f;
            var wind = new SWSaberPose(aim * (thrust ? 0.05f : 0.01f) + lateral * sign * (dual ? 0.24f : 0.18f),
                _attackAim + new Angle(sign * windAngle), 0.25f);
            var cut = new SWSaberPose(aim * (thrust ? 0.30f : power ? 0.25f : 0.21f) - lateral * sign * (thrust ? 0.03f : dual ? 0.20f : 0.14f),
                _attackAim + new Angle(sign * cutAngle), 1f);
            var prepare = power ? 0.085f : thrust ? 0.055f : 0.075f;
            var strike = power ? 0.17f : thrust ? 0.12f : 0.15f;
            if (!_heavy) { prepare *= 0.85f; strike *= 0.85f; }
            target = attackAge < prepare ? Mix(_origin, wind, Smooth(attackAge / prepare)) :
                attackAge < prepare + strike ? Mix(wind, cut, Smooth((attackAge - prepare) / strike)) :
                Mix(cut, idle, Smooth((attackAge - prepare - strike) / (0.58f - prepare - strike)));
        }
        else
        {
            target = Mix(_pose, idle, 1f - MathF.Exp(-dt * 11f));
        }
        // An ordinary hit adds a brief impulse without replacing the attack trajectory.
        if (!_parried && impactAge >= 0f && impactAge < 0.16f)
        {
            var impulse = MathF.Sin(MathF.PI * impactAge / 0.16f);
            target = new SWSaberPose(target.Grip - _impactToward.ToWorldVec() * (0.045f * impulse),
                target.Blade + new Angle(hand * 0.12f * impulse), MathF.Max(target.Trail, 0.45f * impulse));
        }
        _pose = target;
        return _pose;
    }

    private static SWSaberPose Mix(SWSaberPose a, SWSaberPose b, float t)
    {
        var delta = MathF.Atan2(MathF.Sin((float)(b.Blade.Theta - a.Blade.Theta)), MathF.Cos((float)(b.Blade.Theta - a.Blade.Theta)));
        return new SWSaberPose(Vector2.Lerp(a.Grip, b.Grip, t), a.Blade + new Angle(delta * t), a.Trail + (b.Trail - a.Trail) * t);
    }

    private static float Smooth(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
