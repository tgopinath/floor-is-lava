using UnityEngine;
using UnityEngine.InputSystem;

namespace FloorIsLava.Characters
{
    /// <summary>
    /// Local human input: on-screen joystick + buttons on phones, WASD/arrows + Space (jump) + J/F (punch)
    /// in the editor, gamepad. <see cref="Poll"/> runs every frame and latches presses; <see cref="Consume"/> builds
    /// one network input per tick (camera-relative) and clears the latches, so no press is lost between ticks.
    /// </summary>
    public static class PlayerInputSource
    {
        public static Vector2 TouchMove;   // written by UI.VirtualJoystick
        public static bool TouchJump;      // latched by UI buttons
        public static bool TouchPunch;

        static bool _jump, _punch;
        static Vector2 _move;

        public static void Poll()
        {
            Vector2 move = TouchMove;
            bool jump = TouchJump, punch = TouchPunch;
            TouchJump = TouchPunch = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
                if (k != Vector2.zero) move = k;
                jump |= kb.spaceKey.wasPressedThisFrame;
                punch |= kb.jKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame;
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.leftStick.ReadValue().sqrMagnitude > 0.04f) move = pad.leftStick.ReadValue();
                jump |= pad.buttonSouth.wasPressedThisFrame;
                punch |= pad.buttonWest.wasPressedThisFrame;
            }
            _move = move;
            _jump |= jump; _punch |= punch;
        }

        public static KKInput Consume()
        {
            Poll();
            Vector2 move = _move;
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (cam != null && move != Vector2.zero)
            {
                Vector3 f = cam.forward; f.y = 0; f.Normalize();
                Vector3 r = cam.right; r.y = 0; r.Normalize();
                Vector3 w = f * move.y + r * move.x;
                move = new Vector2(w.x, w.z);
            }
            var input = new KKInput { Move = move };
            input.Buttons.Set(KKInput.Jump, _jump);
            input.Buttons.Set(KKInput.Punch, _punch);
            _jump = _punch = false;
            return input;
        }

        public static void Clear() { TouchMove = Vector2.zero; TouchJump = TouchPunch = false; _jump = _punch = false; _move = Vector2.zero; }
    }
}
