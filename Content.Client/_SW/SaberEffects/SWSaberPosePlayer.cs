using System.Numerics;
using Content.Shared._SW.SaberEffects;

namespace Content.Client._SW.SaberEffects;

internal readonly record struct SWSaberPose(Vector2 Grip, Angle Blade, float Trail, float Guard = 0f);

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
    private bool _wasGuard;
    private bool _spinning;
    private bool _exitingGuard;
    private float _exitElapsed;
    private bool _attackSuppressed;
    private Angle _spinAngle;
    private TimeSpan _catchAt = TimeSpan.MinValue;
    private Angle _catchBlade;

    public void Attack(Angle aim, bool heavy, TimeSpan now)
    {
        _sequence = _lastAttack != TimeSpan.MinValue && now >= _lastAttack && (now - _lastAttack).TotalSeconds < 2.2 ? (_sequence + 1) % 3 : 0;
        _lastAttack = now;
        _spinning = false;
        _exitingGuard = false;
        _catchAt = TimeSpan.MinValue;
        _origin = _pose;
        _attackAim = aim;
        _heavy = heavy;
        _attackAt = now;
        _attackSuppressed = false;
    }

    public void Impact(Angle toward, bool parried, TimeSpan now)
    {
        _spinning = false;
        _exitingGuard = false;
        _catchAt = TimeSpan.MinValue;
        _impactOrigin = _pose;
        _impactToward = toward;
        _parried = parried;
        _impactAt = now;
    }

    public void Catch(Angle incomingBlade, TimeSpan now)
    {
        _catchBlade = incomingBlade;
        _catchAt = now;
        _attackAt = TimeSpan.MinValue;
        _impactAt = TimeSpan.MinValue;
        _spinning = false;
        _exitingGuard = false;
    }

    public SWSaberPose Sample(Angle facing, bool leftHand, bool guard, bool dual, SWSaberForm form, TimeSpan now)
    {
        var dt = _initialized ? MathF.Max((float)(now - _lastSample).TotalSeconds, 0f) : 0f;
        _lastSample = now;
        if (!guard && _wasGuard && _spinning)
        {
            _exitingGuard = true;
            _exitElapsed = 0f;
        }
        if (guard && !_wasGuard)
        {
            _exitingGuard = false;
            _attackSuppressed = true;
            _catchAt = TimeSpan.MinValue;
        }
        _wasGuard = guard;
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
        var idle = rest;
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
        var contactActive = _parried && impactAge >= 0f && impactAge < (guard ? 0.20f : 0.35f);
        var attackActive = !_attackSuppressed && !blockedAttack && attackAge >= 0f && attackAge < 0.58f;
        var spin = guard && !contactActive && !attackActive;
        SWSaberPose target;
        if (contactActive)
        {
            var direction = _impactToward.ToWorldVec();
            var contact = new SWSaberPose(direction * 0.20f + side * 0.06f,
                _impactToward + new Angle(hand * 0.65f), 0.75f);
            var recoil = new SWSaberPose(contact.Grip - direction * 0.12f,
                contact.Blade + new Angle(hand * 0.32f), 0.55f);
            target = impactAge < 0.06f ? Mix(_impactOrigin, contact, Smooth(impactAge / 0.06f)) :
                impactAge < 0.11f ? contact :
                impactAge < 0.20f ? Mix(contact, recoil, Smooth((impactAge - 0.11f) / 0.09f)) :
                Mix(recoil, idle, Smooth((impactAge - 0.20f) / 0.15f));
        }
        else if (spin)
        {
            if (!_spinning)
            {
                _spinAngle = _pose.Blade;
                _guard = 0f;
            }
            var decay = MathF.Exp(-dt * 10f);
            var integratedSpeed = dt - (1f - _guard) * (1f - decay) / 10f;
            _guard = 1f - (1f - _guard) * decay;
            var period = form == SWSaberForm.Power ? 0.56f : form == SWSaberForm.Swift ? 0.40f : 0.48f;
            _spinAngle += new Angle(-hand * MathF.Tau * integratedSpeed / period);
            var phase = (float)_spinAngle.Theta;
            var grip = forward * 0.18f + side * 0.06f + new Vector2(MathF.Cos(phase), MathF.Sin(phase)) * 0.035f;
            target = new SWSaberPose(Vector2.Lerp(_pose.Grip, grip, 1f - MathF.Exp(-dt * 12f)),
                _spinAngle, _guard, _guard);
        }
        else if (attackActive)
        {
            var sign = (_sequence == 1 ? -1f : 1f) * hand;
            var thrust = !_heavy && !dual && _sequence == 2 && form != SWSaberForm.Power;
            var power = form == SWSaberForm.Power;
            var aim = _attackAim.ToWorldVec();
            // Positive lateral is clockwise; blade angles use the opposite sign.
            var lateral = new Vector2(aim.Y, -aim.X) * sign;
            var width = dual ? (_heavy ? 0.25f : 0.20f) : power ? 0.20f :
                form == SWSaberForm.Swift ? 0.11f : 0.16f;
            var windAngle = thrust ? 0.18f : dual ? 1.15f : power ? 1.05f :
                form == SWSaberForm.Swift ? 0.55f : 0.85f;
            var cutAngle = thrust ? -0.05f : dual ? -2.35f : power ? -1.05f :
                form == SWSaberForm.Swift ? -0.55f : -0.85f;
            if (_heavy)
            {
                if (!dual) width *= 1.2f;
                windAngle *= 1.2f;
                cutAngle *= 1.2f;
            }
            var wind = new SWSaberPose(aim * (thrust ? 0.02f : 0.04f) + lateral * width,
                _attackAim + new Angle(-sign * windAngle), 0f);
            var cut = new SWSaberPose(aim * (thrust ? 0.34f : power ? 0.24f : 0.22f) -
                                      lateral * (thrust ? 0.02f : width),
                _attackAim + new Angle(-sign * cutAngle), 1f);
            var follow = new SWSaberPose(cut.Grip + aim * (power ? 0.035f : 0.015f) - lateral * 0.025f,
                cut.Blade + new Angle(sign * (dual ? 0.32f : power ? 0.24f : 0.10f)), 0f);
            var prepare = power ? 0.085f : form == SWSaberForm.Swift ? 0.045f : 0.065f;
            var strike = dual ? 0.18f : power ? 0.20f : form == SWSaberForm.Swift ? 0.12f : 0.16f;
            if (!_heavy) { prepare *= 0.85f; strike *= 0.9f; }
            target = AttackPose(_origin, wind, cut, follow, idle, aim, attackAge, prepare, strike, dual, power);
        }
        else if (_catchAt != TimeSpan.MinValue && now >= _catchAt && (now - _catchAt).TotalSeconds < 0.25)
        {
            var age = (float)(now - _catchAt).TotalSeconds;
            target = Mix(new SWSaberPose(_pose.Grip, _catchBlade, 0.65f), idle, Smooth(age / 0.25f));
        }
        else if (_exitingGuard)
        {
            target = ExitGuard(_pose, idle, hand, dt, ref _exitElapsed, out var finished);
            if (finished) _exitingGuard = false;
        }
        else
        {
            target = Mix(_pose, idle, 1f - MathF.Exp(-dt * 11f));
        }
        if (contactActive || attackActive || guard) _exitingGuard = false;
        _spinning = spin;
        // An ordinary hit adds a brief impulse without replacing the attack trajectory.
        if (!_parried && impactAge >= 0f && impactAge < 0.16f)
        {
            var impulse = MathF.Sin(MathF.PI * impactAge / 0.16f);
            target = new SWSaberPose(target.Grip - _impactToward.ToWorldVec() * (0.045f * impulse),
                target.Blade + new Angle(hand * 0.12f * impulse), MathF.Max(target.Trail, 0.45f * impulse), target.Guard);
        }
        if (spin) _spinAngle = target.Blade;
        else target = target with { Guard = 0f };
        _pose = target;
        // Expose the gesture relative to this form's resting grip; the held
        // renderer anchors that gesture to the hand in the displayed frame.
        return _pose with { Grip = _pose.Grip - rest.Grip };
    }

    private static SWSaberPose ExitGuard(SWSaberPose current, SWSaberPose idle, float hand, float dt,
        ref float elapsed, out bool finished)
    {
        // A brief, slowing continuation before steering toward the current stance.
        const float coast = 0.03f;
        const float maxSpeed = 13.2f;
        var coastTime = MathF.Min(dt, MathF.Max(0f, coast - elapsed));
        var startWeight = Math.Clamp(1f - elapsed / coast, 0f, 1f);
        var endWeight = Math.Clamp(1f - (elapsed + coastTime) / coast, 0f, 1f);
        var angle = current.Blade + new Angle(-hand * maxSpeed * coastTime * (startWeight + endWeight) * 0.5f);
        var delta = MathF.Atan2(MathF.Sin((float)(idle.Blade.Theta - angle.Theta)),
            MathF.Cos((float)(idle.Blade.Theta - angle.Theta)));
        var remaining = dt - coastTime;
        var step = Math.Clamp(delta * (1f - MathF.Exp(-remaining * 15f)), -maxSpeed * remaining, maxSpeed * remaining);
        angle += new Angle(step);
        elapsed += dt;
        finished = elapsed >= coast && MathF.Abs(delta - step) < 0.01f;
        var blend = 1f - MathF.Exp(-dt * 11f);
        return new SWSaberPose(Vector2.Lerp(current.Grip, idle.Grip, blend), angle,
            current.Trail * (1f - blend), 0f);
    }

    private static SWSaberPose AttackPose(SWSaberPose origin, SWSaberPose wind, SWSaberPose cut,
        SWSaberPose follow, SWSaberPose idle, Vector2 aim, float age, float prepare, float strike,
        bool dual, bool power)
    {
        if (age < prepare)
            return Mix(origin, wind, Smooth(age / prepare)) with { Trail = 0f };

        if (age < prepare + strike)
        {
            var progress = Smooth((age - prepare) / strike);
            // Preserve the intended rotation for a staff, including sweeps wider than pi.
            var blade = dual
                ? wind.Blade + new Angle((cut.Blade.Theta - wind.Blade.Theta) * progress)
                : Mix(wind, cut, progress).Blade;
            var grip = Vector2.Lerp(wind.Grip, cut.Grip, progress) +
                       aim * (MathF.Sin(MathF.PI * progress) * 0.035f);
            return new SWSaberPose(grip, blade, MathF.Sin(MathF.PI * progress) * 0.9f + 0.1f * progress);
        }

        var after = age - prepare - strike;
        var followTime = power ? 0.10f : 0.06f;
        if (after < followTime)
            return Mix(cut with { Trail = 0.1f }, follow, Smooth(after / followTime));
        return Mix(follow, idle, Smooth((after - followTime) / (0.58f - prepare - strike - followTime)))
            with { Trail = 0f };
    }

    private static SWSaberPose Mix(SWSaberPose a, SWSaberPose b, float t)
    {
        var delta = MathF.Atan2(MathF.Sin((float)(b.Blade.Theta - a.Blade.Theta)), MathF.Cos((float)(b.Blade.Theta - a.Blade.Theta)));
        return new SWSaberPose(Vector2.Lerp(a.Grip, b.Grip, t), a.Blade + new Angle(delta * t), a.Trail + (b.Trail - a.Trail) * t, a.Guard + (b.Guard - a.Guard) * t);
    }

    private static float Smooth(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
