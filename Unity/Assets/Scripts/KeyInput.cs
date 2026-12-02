using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// The keyboard, for the PC build (the user, 2026-12-01: "还有很多键位没搞，你把键位那些搞一下"). Alike with project1's
    /// game where the two share a meaning (Space / Enter go on and do the main thing, Esc goes back, M the map, W A S D or the
    /// arrows move, Alt+Enter full screen). GameFlow.HandleKeys hands the keys to whatever is on top; KeyHelp (F1) lists
    /// them all.
    /// </summary>
    public static class KeyInput
    {
        static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
        static readonly Key[] Pad = { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };

        public static Keyboard Kb => Keyboard.current;

        public static bool Down(Key k) => Kb != null && Kb[k].wasPressedThisFrame;
        public static bool Held(Key k) => Kb != null && Kb[k].isPressed;

        /// <summary>Space or Enter: go on, confirm, the main thing.</summary>
        public static bool Go => Down(Key.Space) || Down(Key.Enter) || Down(Key.NumpadEnter);

        /// <summary>Esc: back, close.</summary>
        public static bool Back => Down(Key.Escape);

        /// <summary>The number key (1–9, the top row or the keypad) pressed this frame, from 0; -1 for none.</summary>
        public static int Number()
        {
            if (Kb == null) return -1;
            for (int i = 0; i < Digits.Length; i++)
                if (Down(Digits[i]) || Down(Pad[i])) return i;
            return -1;
        }

        /// <summary>Presses the n-th (from 0) button that is up and can be pressed under a parent, in their order there.</summary>
        public static bool PressNth(Transform parent, int n)
        {
            if (parent == null || n < 0) return false;
            int k = 0;
            foreach (var b in parent.GetComponentsInChildren<Button>(false))
            {
                if (!b.isActiveAndEnabled || !b.interactable) continue;
                if (k++ == n)
                {
                    b.onClick.Invoke();
                    return true;
                }
            }
            return false;
        }
    }
}
