using System;
using JetBrains.Annotations;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.InputSystem.FlightMenuController.Flap
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlapFlightMenuController : AbstractAvionicsBusClient
    {
        [NonSerialized] public int flapLeverIndex;
        [NonSerialized] public string flapStatusText;

        public float[] flapDetents = { 0, 0, 10, 15, 20, 35 };
        public float[] slatDetents = { 0, 18, 18, 22, 22, 27 };

        public KeyCode desktopKey = KeyCode.F;
        public KeyCode desktopFlapUpKey = KeyCode.Alpha1;
        public KeyCode desktopFlapDownKey = KeyCode.Alpha2;
        public int flapLeverDetent = 5;

        private bool _busReady;
        private string _lastStatusText;

        private const AvionicsBusBoolDataIds IsPilotId =
            AvionicsBusBoolDataIds.Sim_Infrequent_IsPilot;

        private const AvionicsBusIntDataIds LeverIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex;

        private const AvionicsBusIntDataIds TargetDetentIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex;

        private const AvionicsBusIntDataIds FlapActualPositionId =
            AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition;

        private const AvionicsBusFloatDataIds SlatAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle;

        private const AvionicsBusFloatDataIds FlapAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_FlapAngle;

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeInt(LeverIndexId, nameof(_OnLeverIndexChanged));
            _busReady = true;
            _OnLeverIndexChanged();
        }

        public void _OnLeverIndexChanged()
        {
            if (!_busReady) return;
            flapLeverIndex = _ReadInt(LeverIndexId);
        }

        private void Update()
        {
            if (!_busReady) return;

            if (_ReadBool(IsPilotId))
            {
                HandleDesktopInput();
            }

            var statusText = BuildStatusText();
            if (statusText != _lastStatusText)
            {
                _lastStatusText = statusText;
                flapStatusText = statusText;
            }
        }

        private void HandleDesktopInput()
        {
            if (flapLeverDetent <= 0) return;

            if (Input.GetKeyDown(desktopKey))
            {
                var next = (_ReadInt(LeverIndexId) + 1) % flapLeverDetent;
                flapLeverIndex = next;
                _WriteAndNotifyInt(LeverIndexId, next);
            }

            if (Input.GetKeyDown(desktopFlapUpKey))
            {
                var current = _ReadInt(LeverIndexId);
                if (current > 0)
                {
                    var next = current - 1;
                    flapLeverIndex = next;
                    _WriteAndNotifyInt(LeverIndexId, next);
                }
            }

            if (Input.GetKeyDown(desktopFlapDownKey))
            {
                var current = _ReadInt(LeverIndexId);
                if (current < flapLeverDetent - 1)
                {
                    var next = current + 1;
                    flapLeverIndex = next;
                    _WriteAndNotifyInt(LeverIndexId, next);
                }
            }
        }

        [PublicAPI]
        public void ApplyFlapLeverIndex()
        {
            if (!_busReady || flapLeverDetent <= 0) return;

            var clamped = Mathf.Clamp(flapLeverIndex, 0, flapLeverDetent - 1);
            flapLeverIndex = clamped;
            if (clamped != _ReadInt(LeverIndexId))
            {
                _WriteAndNotifyInt(LeverIndexId, clamped);
            }
        }

        private string BuildStatusText()
        {
            var detentIndex = _ReadInt(FlapActualPositionId);
            var isMoving = detentIndex < 0;
            var targetDetentIndex = _ReadInt(TargetDetentIndexId);

            var currentFlapPositionText = isMoving ? GetMovingFlapPositionText() : GetFlapPositionText(detentIndex);
            var targetFlapPositionText = GetFlapPositionText(targetDetentIndex);

            if (!isMoving && detentIndex == targetDetentIndex) return currentFlapPositionText;

            return currentFlapPositionText + " -> " + targetFlapPositionText;
        }

        private string GetMovingFlapPositionText()
        {
            var currentSlatAngle = _ReadFloat(SlatAngleId);
            var currentFlapAngle = _ReadFloat(FlapAngleId);

            for (var index = slatDetents.Length - 1; index >= 0; index--)
            {
                var slatAngle = slatDetents[index];
                var flapAngle = flapDetents[index];

                if (currentSlatAngle > slatAngle && currentFlapAngle > flapAngle)
                    return "> " + GetFlapPositionText(index);

                if (Mathf.Approximately(currentSlatAngle, slatAngle) && Mathf.Approximately(currentFlapAngle, flapAngle))
                    return GetFlapPositionText(index) + "~";
            }

            return "Unknown";
        }

        private string GetFlapPositionText(int index)
        {
            switch (index)
            {
                case 0:
                    return "UP";
                case 1:
                    return "1";
                case 2:
                    return "1+F";
                case 3:
                    return "2";
                case 4:
                    return "3";
                case 5:
                    return "FULL";
            }

            return index.ToString();
        }
    }
}
