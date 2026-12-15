using System.Diagnostics;

namespace OniProbe.Harness.Platform;

/// <summary>The desktop's real input events, as <see cref="OsInput"/> sends them to the player's game window.</summary>
public interface IDesktopInput
{
    /// <summary>Brings the game's window to the front with the keyboard focus; true when it has it.</summary>
    bool Focus(Process game);

    /// <summary>The screen point of a point in the game window's client area.</summary>
    (int X, int Y) ToScreen(Process game, int x, int y);

    void MoveTo((int X, int Y) screen);

    void Button(bool right, bool down);

    /// <summary>One wheel notch, up (away from the user) or down.</summary>
    void Wheel(bool up);

    /// <summary>Presses or releases a key named as <see cref="OsInput.KeyName"/> returns it.</summary>
    void Key(string name, bool down);
}
