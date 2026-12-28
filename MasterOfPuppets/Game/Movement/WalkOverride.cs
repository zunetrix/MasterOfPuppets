using System;

namespace MasterOfPuppets.Movement;

/// <summary>
/// Lets a move change the walk setting and put the user's own back afterwards. A change the user makes meanwhile counts:
/// it is what the move reads in <see cref="UserWalking"/>, and what is put back.
/// </summary>
internal sealed class WalkOverride(Func<bool> read, Action<bool> write) {
    private bool? _user;
    private bool _applied;

    /// <summary>The user's choice, whatever the running move applies.</summary>
    public bool UserWalking {
        get {
            NoticeToggle();
            return _user ?? read();
        }
        set {
            if (_user == null)
                write(value);
            else
                _user = value;
        }
    }

    public void Apply(bool walk) {
        NoticeToggle();
        _user ??= read();
        _applied = walk;
        write(walk);
    }

    public void Release() {
        if (_user == null)
            return;
        var walking = UserWalking;
        _user = null;
        write(walking);
    }

    /// <summary>The game's walk key flips the setting, so when it is not what was applied, the user pressed it.</summary>
    private void NoticeToggle() {
        if (_user is not { } walking || read() == _applied)
            return;
        _user = !walking;
        _applied = !_applied;
    }
}
