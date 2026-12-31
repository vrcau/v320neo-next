using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Fac
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.Fac)]
    public sealed class FacComputer : AbstractAvionicsBusClient
    {
        private const float FlapUpMaxAoA = 7f;
        private const float Flap1MaxAoa = 9.5f;
        private const float Flap2MaxAoa = 9.5f;
        private const float Flap3MaxAoa = 9.5f;
        private const float FlapFullMaxAoa = 9.5f;

        private const float Vmo = 320;
        private const float Vle = 280;

        private const float Vfe1 = 230;
        private const float Vfe1F = 215;
        private const float Vfe2 = 200;
        private const float Vfe3 = 185;
        private const float VfeFull = 170;
        private const float VfeNextMaxAltFt = 20000f;

        private float _lastValidVStall;
        private float _lastValidAlphaProtectSpeed;
        private float _lastValidLowestSelectableSpeed;

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetCachedSpeeds();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            ResetCachedSpeeds();
        }

        private void ResetCachedSpeeds()
        {
            _lastValidVStall = 0f;
            _lastValidAlphaProtectSpeed = 0f;
            _lastValidLowestSelectableSpeed = 0f;
        }

        private void FixedUpdate()
        {
            var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var ias = Mathf.Max(0f, _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed));
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var gLoad = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load);

            var maxAoa = GetMaxAoa();
            var protectionAoa = maxAoa - 1f;
            var vlsAoa = maxAoa - 2f;

            float vStall;
            float alphaProtectSpeed;
            float lowestSelectableSpeed;

            if (aoa > 0f)
            {
                vStall = ias * Mathf.Sqrt(aoa / maxAoa);
                alphaProtectSpeed = ias * Mathf.Sqrt(aoa / protectionAoa);
                lowestSelectableSpeed = ias * Mathf.Sqrt(aoa / vlsAoa);

                if (!grounded)
                {
                    _lastValidVStall = vStall;
                    _lastValidAlphaProtectSpeed = alphaProtectSpeed;
                    _lastValidLowestSelectableSpeed = lowestSelectableSpeed;
                }
                else
                {
                    ResetCachedSpeeds();
                }
            }
            else if (grounded)
            {
                ResetCachedSpeeds();
                vStall = 0f;
                alphaProtectSpeed = 0f;
                lowestSelectableSpeed = 0f;
            }
            else
            {
                vStall = _lastValidVStall;
                alphaProtectSpeed = _lastValidAlphaProtectSpeed;
                lowestSelectableSpeed = _lastValidLowestSelectableSpeed;
            }

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAoa, maxAoa);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa, protectionAoa);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_Stall_Warning_Speed, vStall);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAlphaSpeed, vStall);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_AlphaProtectionSpeed, alphaProtectSpeed);
            _WriteFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed, lowestSelectableSpeed);

            UpdateVMax();
            UpdateVfeNext();
        }

        private void UpdateVMax()
        {
            var targetFlapIndex = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex);
            var vMax = Vmo;
            switch (targetFlapIndex)
            {
                case 1:
                    vMax = Vfe1;
                    break;
                case 2:
                    vMax = Vfe1F;
                    break;
                case 3:
                    vMax = Vfe2;
                    break;
                case 4:
                    vMax = Vfe3;
                    break;
                case 5:
                    vMax = VfeFull;
                    break;
            }

            if (!_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_LandingGear_Sync_GearLeverUp)) 
            {
                vMax = Mathf.Min(vMax, Vle);
            }

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed, vMax);
        }

        private void UpdateVfeNext()
        {
            var altFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var vfeNext = 0f;
            if (altFt < VfeNextMaxAltFt)
            {
                var targetFlapIndex = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex);
                switch (targetFlapIndex)
                {
                    case 0:
                        vfeNext = Vfe1;
                        break;
                    case 1:
                    case 2:
                        vfeNext = Vfe2;
                        break;
                    case 3:
                        vfeNext = Vfe3;
                        break;
                    case 4:
                        vfeNext = VfeFull;
                        break;
                    default:
                        vfeNext = 0f;
                        break;
                }
            }

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_VfeNext, vfeNext);
        }

        private float GetMaxAoa()
        {
            var flapIndex = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition);
            // Negative value mean we are moving toward -index-1
            if (flapIndex < 0) flapIndex = -flapIndex - 1;
            switch (flapIndex)
            {
                case 1:
                case 2:
                    return Flap1MaxAoa;
                case 3:
                    return Flap2MaxAoa;
                case 4:
                    return Flap3MaxAoa;
                case 5:
                    return FlapFullMaxAoa;
                default:
                    return FlapUpMaxAoA;
            }
        }
    }
}