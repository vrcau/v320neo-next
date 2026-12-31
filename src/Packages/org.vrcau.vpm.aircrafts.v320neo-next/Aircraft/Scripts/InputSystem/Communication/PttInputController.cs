using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.Communication;
using VAU.V320NeoNext.Runtime.Systems.Communication.Audio;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.Communication
{
    public static class VrPttBindings
    {
        public const int None = 0;
        public const int ButtonA = 1;
        public const int ButtonB = 2;
        public const int ButtonX = 3;
        public const int ButtonY = 4;
        public const int LeftStickClick = 5;
        public const int RightStickClick = 6;
        public const int LeftIndexTrigger = 7;
        public const int RightIndexTrigger = 8;
        public const int LeftHandTrigger = 9;
        public const int RightHandTrigger = 10;
        public const int Count = 11;

        public static string GetDisplayName(int id)
        {
            switch (id)
            {
                case ButtonA: return "A";
                case ButtonB: return "B";
                case ButtonX: return "X";
                case ButtonY: return "Y";
                case LeftStickClick: return "L STICK";
                case RightStickClick: return "R STICK";
                case LeftIndexTrigger: return "L TRIG";
                case RightIndexTrigger: return "R TRIG";
                case LeftHandTrigger: return "L GRIP";
                case RightHandTrigger: return "R GRIP";
                default: return "UNBOUND";
            }
        }
    }

    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.CommPttInput)]
    public sealed class PttInputController : UdonSharpBehaviour
    {
        private const byte CaptureNone = 0;
        private const byte CaptureDesktop = 1;
        private const byte CaptureVr = 2;

        public AudioManagementUnit audioManagementUnit;
        public CommInputBindingStorage bindingStorage;
        public PttBindingMenuController menuController;
        public KeyCode defaultDesktopPttKey = KeyCode.V;
        public float triggerPressThreshold = 0.75f;
        public float captureTimeoutSeconds = 8f;

        [NonSerialized] private VRCPlayerApi _localPlayer;
        [NonSerialized] private bool _isInVr;
        [NonSerialized] private bool _bindingsLoaded;
        [NonSerialized] private KeyCode _desktopPttKey;
        [NonSerialized] private int _vrPttBinding;
        [NonSerialized] private byte _captureMode;
        [NonSerialized] private float _captureStartTime;
        [NonSerialized] private bool[] _prevVrPressed;
        [NonSerialized] private KeyCode[] _capturableDesktopKeys;

        public bool IsInVr => _isInVr;
        public bool IsCapturing => _captureMode != CaptureNone;
        public KeyCode DesktopPttKey => _desktopPttKey;
        public int VrPttBinding => _vrPttBinding;

        private void Start()
        {
            _localPlayer = Networking.LocalPlayer;
            _isInVr = Utilities.IsValid(_localPlayer) && _localPlayer.IsUserInVR();

            if (!_bindingsLoaded && _desktopPttKey == KeyCode.None)
            {
                _desktopPttKey = defaultDesktopPttKey;
            }

            _prevVrPressed = new bool[VrPttBindings.Count];
            _capturableDesktopKeys = new KeyCode[]
            {
                KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F, KeyCode.G, KeyCode.H,
                KeyCode.I, KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P,
                KeyCode.Q, KeyCode.R, KeyCode.S, KeyCode.T, KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X,
                KeyCode.Y, KeyCode.Z,
                KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
                KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
                KeyCode.Space, KeyCode.Tab, KeyCode.CapsLock,
                KeyCode.LeftShift, KeyCode.RightShift,
                KeyCode.LeftControl, KeyCode.RightControl,
                KeyCode.LeftAlt, KeyCode.RightAlt,
                KeyCode.Mouse3, KeyCode.Mouse4,
                KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6,
                KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12,
                KeyCode.BackQuote, KeyCode.Minus, KeyCode.Equals,
                KeyCode.LeftBracket, KeyCode.RightBracket,
                KeyCode.Semicolon, KeyCode.Quote,
                KeyCode.Comma, KeyCode.Period, KeyCode.Slash
            };

            NotifyMenu();
        }

        private void OnDisable()
        {
            _captureMode = CaptureNone;
            if (audioManagementUnit != null)
            {
                audioManagementUnit._SetSidestickPtt(false);
            }
            NotifyMenu();
        }

        public override void PostLateUpdate()
        {
            if (_captureMode != CaptureNone)
            {
                if (audioManagementUnit != null)
                {
                    audioManagementUnit._SetSidestickPtt(false);
                }

                if (Time.time - _captureStartTime >= captureTimeoutSeconds)
                {
                    _CancelCapture();
                    return;
                }

                if (_captureMode == CaptureDesktop)
                {
                    PollDesktopCapture();
                }
                else
                {
                    PollVrCapture();
                }
                return;
            }

            if (audioManagementUnit == null) return;

            if (audioManagementUnit.LocalSeat == CommSeats.None)
            {
                audioManagementUnit._SetSidestickPtt(false);
                return;
            }

            bool pressed = _isInVr
                ? IsVrBindingPressed(_vrPttBinding)
                : (_desktopPttKey != KeyCode.None && Input.GetKey(_desktopPttKey));
            audioManagementUnit._SetSidestickPtt(pressed);
        }

        public void _ApplyLoadedBindings(KeyCode desktopKey, int vrBindingId)
        {
            _bindingsLoaded = true;
            _desktopPttKey = desktopKey;
            _vrPttBinding = (vrBindingId >= VrPttBindings.None && vrBindingId < VrPttBindings.Count)
                ? vrBindingId
                : VrPttBindings.None;
            NotifyMenu();
        }

        public void _SetDesktopPttKey(KeyCode key)
        {
            _bindingsLoaded = true;
            _desktopPttKey = key;
            if (bindingStorage != null)
            {
                bindingStorage._SaveDesktopPttKey(key);
            }
            NotifyMenu();
        }

        public void _SetVrPttBinding(int vrBindingId)
        {
            _bindingsLoaded = true;
            _vrPttBinding = (vrBindingId >= VrPttBindings.None && vrBindingId < VrPttBindings.Count)
                ? vrBindingId
                : VrPttBindings.None;
            if (bindingStorage != null)
            {
                bindingStorage._SaveVrPttBinding(_vrPttBinding);
            }
            NotifyMenu();
        }

        public void _BeginCaptureBinding()
        {
            if (_isInVr)
            {
                _BeginCaptureVrButton();
            }
            else
            {
                _BeginCaptureDesktopKey();
            }
        }

        public void _BeginCaptureDesktopKey()
        {
            _captureMode = CaptureDesktop;
            _captureStartTime = Time.time;
            NotifyMenu();
        }

        public void _BeginCaptureVrButton()
        {
            if (_prevVrPressed == null || _prevVrPressed.Length < VrPttBindings.Count)
            {
                _prevVrPressed = new bool[VrPttBindings.Count];
            }

            for (int id = 1; id < VrPttBindings.Count; id++)
            {
                _prevVrPressed[id] = IsVrBindingPressed(id);
            }

            _captureMode = CaptureVr;
            _captureStartTime = Time.time;
            NotifyMenu();
        }

        public void _CancelCapture()
        {
            _captureMode = CaptureNone;
            NotifyMenu();
        }

        public void _ClearCurrentBinding()
        {
            _captureMode = CaptureNone;
            if (_isInVr)
            {
                _SetVrPttBinding(VrPttBindings.None);
            }
            else
            {
                _SetDesktopPttKey(KeyCode.None);
            }
        }

        public void _ResetCurrentBindingToDefault()
        {
            _captureMode = CaptureNone;
            if (_isInVr)
            {
                _SetVrPttBinding(VrPttBindings.None);
            }
            else
            {
                _SetDesktopPttKey(defaultDesktopPttKey);
            }
        }

        public void _CycleVrBinding(int delta)
        {
            _captureMode = CaptureNone;
            int count = VrPttBindings.Count;
            int next = ((_vrPttBinding + delta) % count + count) % count;
            _SetVrPttBinding(next);
        }

        public string _GetCurrentBindingLabel()
        {
            if (_captureMode == CaptureDesktop) return "PTT: PRESS KEY...";
            if (_captureMode == CaptureVr) return "PTT: PRESS VR BTN...";
            if (_isInVr) return "PTT: " + VrPttBindings.GetDisplayName(_vrPttBinding);
            return "PTT: " + (_desktopPttKey == KeyCode.None ? "UNBOUND" : _desktopPttKey.ToString());
        }

        private void PollDesktopCapture()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _CancelCapture();
                return;
            }

            if (_capturableDesktopKeys == null) return;
            for (int i = 0; i < _capturableDesktopKeys.Length; i++)
            {
                KeyCode key = _capturableDesktopKeys[i];
                if (Input.GetKeyDown(key))
                {
                    _captureMode = CaptureNone;
                    _SetDesktopPttKey(key);
                    return;
                }
            }
        }

        private void PollVrCapture()
        {
            if (_prevVrPressed == null) return;
            for (int id = 1; id < VrPttBindings.Count; id++)
            {
                bool down = IsVrBindingPressed(id);
                bool rising = down && !_prevVrPressed[id];
                _prevVrPressed[id] = down;

                if (rising)
                {
                    _captureMode = CaptureNone;
                    _SetVrPttBinding(id);
                    return;
                }
            }
        }

        private bool IsVrBindingPressed(int bindingId)
        {
            switch (bindingId)
            {
                case VrPttBindings.ButtonA: return Input.GetButton("Oculus_CrossPlatform_Button1");
                case VrPttBindings.ButtonB: return Input.GetButton("Oculus_CrossPlatform_Button2");
                case VrPttBindings.ButtonX: return Input.GetButton("Oculus_CrossPlatform_Button3");
                case VrPttBindings.ButtonY: return Input.GetButton("Oculus_CrossPlatform_Button4");
                case VrPttBindings.LeftStickClick: return Input.GetButton("Oculus_CrossPlatform_PrimaryThumbstick");
                case VrPttBindings.RightStickClick: return Input.GetButton("Oculus_CrossPlatform_SecondaryThumbstick");
                case VrPttBindings.LeftIndexTrigger: return Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger") >= triggerPressThreshold;
                case VrPttBindings.RightIndexTrigger: return Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger") >= triggerPressThreshold;
                case VrPttBindings.LeftHandTrigger: return Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryHandTrigger") >= triggerPressThreshold;
                case VrPttBindings.RightHandTrigger: return Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryHandTrigger") >= triggerPressThreshold;
                default: return false;
            }
        }

        private void NotifyMenu()
        {
            if (menuController != null)
            {
                menuController._RefreshDisplay();
            }
        }
    }
}
