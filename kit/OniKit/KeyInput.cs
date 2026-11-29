using TMPro;
using UnityEngine;

namespace OniKit
{
    /// <summary>Keyboard state shared by the features that read keys themselves.</summary>
    internal static class KeyInput
    {
        public static bool ShiftHeld()
        {
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        /// <summary>True while a text field has the keyboard: a window's own shortcuts must leave the keys to it.</summary>
        public static bool TextFieldFocused()
        {
            UnityEngine.EventSystems.EventSystem events = UnityEngine.EventSystems.EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
        }
    }
}
