using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon
{
    /// <summary>
    /// 无线电导航物理几何与有效扇区计算工具（MMR / VOR / ADF 共享）。
    /// <para>
    /// 正负号约定：
    /// <list type="bullet">
    /// <item><description>LOC / VOR 航道偏差：Fly-Right 为正（飞机在航道左侧，指针/菱形偏右），单位为度。</description></item>
    /// <item><description>G/S 偏差：Fly-Up 为正（飞机在下滑道下方，菱形偏上），单位为度。</description></item>
    /// </list>
    /// </para>
    /// </summary>
    public static class RadioNavMath
    {
        public const float MetersPerNauticalMile = 1852.0f;

        // ICAO Annex 10 ILS 航向道有效扇区
        public const float LocalizerWideMaxRangeMeters = 10.0f * MetersPerNauticalMile;
        public const float LocalizerWideHalfAngleDeg = 35.0f;
        public const float LocalizerNarrowMaxRangeMeters = 18.0f * MetersPerNauticalMile;
        public const float LocalizerNarrowHalfAngleDeg = 10.0f;
        public const float LocalizerBackCourseMaxRangeMeters = 10.0f * MetersPerNauticalMile;
        public const float LocalizerBackCourseHalfAngleDeg = 10.0f;

        // ICAO Annex 10 ILS 下滑道有效扇区
        public const float GlideSlopeMaxRangeMeters = 10.0f * MetersPerNauticalMile;
        public const float GlideSlopeMaxLateralAngleDeg = 8.0f;
        public const float GlideSlopeDefaultAngleDeg = 3.0f;
        public const float GlideSlopeBelowRatio = 0.55f; // 0.45 * theta 下限 -> 低于下滑道 +0.55 * theta
        public const float GlideSlopeAboveRatio = 0.75f; // 1.75 * theta 上限 -> 高于下滑道 -0.75 * theta

        // VOR / ADF 有效范围
        public const float VorMaxRangeMeters = 200.0f * MetersPerNauticalMile;
        public const float VorConeOfConfusionSinThreshold = 0.70710678f; // sin(45 deg)
        public const float AdfMaxRangeMeters = 100.0f * MetersPerNauticalMile;

        public static float NormalizeAngle360(float angleDeg)
        {
            var normalized = angleDeg % 360.0f;
            return normalized < 0.0f ? normalized + 360.0f : normalized;
        }

        public static int NormalizeCourseDeg(int courseDeg)
        {
            var normalized = courseDeg % 360;
            return normalized < 0 ? normalized + 360 : normalized;
        }

        public static float ComputeDmeDistanceNm(Vector3 antennaPosition, Vector3 dmePosition)
        {
            return Vector3.Distance(antennaPosition, dmePosition) / MetersPerNauticalMile;
        }

        /// <summary>
        /// 计算由磁航向（含磁差）对应的水平单位向量。
        /// 磁差符号与 VirtualCNS.NavaidDatabase 保持一致。
        /// </summary>
        public static Vector3 MagneticCourseToHorizontalVector(float magneticCourseDeg, float magneticDeclinationDeg)
        {
            return Quaternion.AngleAxis(magneticCourseDeg - magneticDeclinationDeg, Vector3.up) * Vector3.forward;
        }

        /// <summary>
        /// 由水平方向向量换算磁方位（0~360°）。
        /// </summary>
        public static float HorizontalVectorToMagneticBearing(Vector3 horizontalVector, float magneticDeclinationDeg)
        {
            if (horizontalVector.x * horizontalVector.x + horizontalVector.z * horizontalVector.z < 1e-6f)
            {
                return 0.0f;
            }

            var trueBearingDeg = Mathf.Atan2(horizontalVector.x, horizontalVector.z) * Mathf.Rad2Deg;
            return NormalizeAngle360(trueBearingDeg + magneticDeclinationDeg);
        }

        /// <summary>
        /// 计算台站相对于飞机机头的水平相对方位（0~360°，0 = 正前，90 = 正右）。
        /// </summary>
        public static float ComputeRelativeBearingDeg(Transform receiverTransform, Vector3 toStation)
        {
            var horizontalToStation = new Vector3(toStation.x, 0.0f, toStation.z);
            if (horizontalToStation.sqrMagnitude < 1e-6f)
            {
                return 0.0f;
            }

            var forward = receiverTransform.forward;
            var horizontalForward = new Vector3(forward.x, 0.0f, forward.z);
            if (horizontalForward.sqrMagnitude < 1e-6f)
            {
                return 0.0f;
            }

            var signedAngle = Vector3.SignedAngle(horizontalForward.normalized, horizontalToStation, Vector3.up);
            return NormalizeAngle360(signedAngle);
        }

        /// <summary>
        /// 计算 ILS 航向道物理磁航向（VirtualCNS 中 LOC 进近方向为 -navaidTransform.forward）。
        /// </summary>
        public static float ComputeLocalizerMagneticCourseDeg(Transform localizerTransform, float magneticDeclinationDeg)
        {
            var inboundDir = -localizerTransform.forward;
            return HorizontalVectorToMagneticBearing(inboundDir, magneticDeclinationDeg);
        }

        /// <summary>
        /// 计算 ILS 航向道（LOC）偏差角度与有效状态。
        /// Fly-Right 为正（飞机在航道左侧，需要向右修正）。
        /// </summary>
        public static void ComputeLocalizer(
            Vector3 antennaPosition,
            Vector3 localizerPosition,
            Vector3 localizerForward,
            out float deviationDeg,
            out bool isValid,
            out bool isBackCourse)
        {
            var toStation = localizerPosition - antennaPosition;
            var horizontalToStation = new Vector3(toStation.x, 0.0f, toStation.z);
            var distanceMeters = horizontalToStation.magnitude;

            if (distanceMeters < 1e-3f)
            {
                deviationDeg = 0.0f;
                isValid = false;
                isBackCourse = false;
                return;
            }

            var inboundDir = new Vector3(-localizerForward.x, 0.0f, -localizerForward.z);
            if (inboundDir.sqrMagnitude < 1e-6f)
            {
                deviationDeg = 0.0f;
                isValid = false;
                isBackCourse = false;
                return;
            }

            inboundDir.Normalize();
            var rightOfInbound = Vector3.Cross(Vector3.up, inboundDir).normalized;

            var dotForward = Vector3.Dot(horizontalToStation, inboundDir);
            var dotRight = Vector3.Dot(horizontalToStation, rightOfInbound);

            isBackCourse = dotForward < 0.0f;
            deviationDeg = Mathf.Atan2(dotRight, Mathf.Abs(dotForward)) * Mathf.Rad2Deg;

            var absDeviationDeg = Mathf.Abs(deviationDeg);
            if (isBackCourse)
            {
                isValid = distanceMeters <= LocalizerBackCourseMaxRangeMeters &&
                          absDeviationDeg <= LocalizerBackCourseHalfAngleDeg;
            }
            else
            {
                isValid = (distanceMeters <= LocalizerWideMaxRangeMeters &&
                           absDeviationDeg <= LocalizerWideHalfAngleDeg) ||
                          (distanceMeters <= LocalizerNarrowMaxRangeMeters &&
                           absDeviationDeg <= LocalizerNarrowHalfAngleDeg);
            }
        }

        /// <summary>
        /// 由下滑道 Transform 的前向向量解析标称下滑角（度）。
        /// </summary>
        public static float ComputeNominalGlideSlopeAngleDeg(Transform glideSlopeTransform)
        {
            if (glideSlopeTransform == null) return GlideSlopeDefaultAngleDeg;

            var angle = Mathf.Asin(Mathf.Clamp(glideSlopeTransform.forward.y, -1.0f, 1.0f)) * Mathf.Rad2Deg;
            return angle > 0.1f ? angle : GlideSlopeDefaultAngleDeg;
        }

        /// <summary>
        /// 计算 ILS 下滑道（G/S）偏差角度与有效状态。
        /// Fly-Up 为正（飞机在下滑道下方，菱形偏上）。
        /// </summary>
        public static void ComputeGlideSlope(
            Vector3 antennaPosition,
            Vector3 glideSlopePosition,
            Vector3 glideSlopeForward,
            Vector3 glideSlopeUp,
            float nominalGlideSlopeAngleDeg,
            float localizerDeviationDeg,
            bool isBackCourse,
            out float deviationDeg,
            out bool isValid)
        {
            var fromGsToAircraft = antennaPosition - glideSlopePosition;
            var distanceMeters = fromGsToAircraft.magnitude;

            if (isBackCourse || distanceMeters < 1e-3f || distanceMeters > GlideSlopeMaxRangeMeters)
            {
                deviationDeg = 0.0f;
                isValid = false;
                return;
            }

            var dotForward = Vector3.Dot(fromGsToAircraft, glideSlopeForward);
            if (dotForward <= 0.0f)
            {
                deviationDeg = 0.0f;
                isValid = false;
                return;
            }

            var dotUp = Vector3.Dot(fromGsToAircraft, glideSlopeUp);
            deviationDeg = Mathf.Atan2(-dotUp, dotForward) * Mathf.Rad2Deg;

            var minDevDeg = -GlideSlopeAboveRatio * nominalGlideSlopeAngleDeg;
            var maxDevDeg = GlideSlopeBelowRatio * nominalGlideSlopeAngleDeg;

            isValid = Mathf.Abs(localizerDeviationDeg) <= GlideSlopeMaxLateralAngleDeg &&
                      deviationDeg >= minDevDeg &&
                      deviationDeg <= maxDevDeg;
        }

        /// <summary>
        /// 计算 VOR 磁方位、相对方位、航道偏差（Fly-Right 为正）以及 To/From 与有效性。
        /// </summary>
        public static void ComputeVor(
            Transform receiverTransform,
            Vector3 antennaPosition,
            Vector3 vorPosition,
            float selectedCourseDeg,
            float magneticDeclinationDeg,
            out float magneticBearingDeg,
            out float relativeBearingDeg,
            out float courseDeviationDeg,
            out bool isValid,
            out bool isTo,
            out bool isFrom)
        {
            var toStation = vorPosition - antennaPosition;
            var distanceMeters = toStation.magnitude;

            if (distanceMeters < 1e-3f || distanceMeters > VorMaxRangeMeters)
            {
                magneticBearingDeg = 0.0f;
                relativeBearingDeg = 0.0f;
                courseDeviationDeg = 0.0f;
                isValid = false;
                isTo = false;
                isFrom = false;
                return;
            }

            // 过台上方 45° 倒锥形静默区
            var inConeOfConfusion = toStation.y < 0.0f &&
                                    (-toStation.y / distanceMeters) > VorConeOfConfusionSinThreshold;

            var horizontalToStation = new Vector3(toStation.x, 0.0f, toStation.z);
            magneticBearingDeg = HorizontalVectorToMagneticBearing(horizontalToStation, magneticDeclinationDeg);
            relativeBearingDeg = ComputeRelativeBearingDeg(receiverTransform, toStation);

            if (inConeOfConfusion || horizontalToStation.sqrMagnitude < 1e-6f)
            {
                courseDeviationDeg = 0.0f;
                isValid = true;
                isTo = false;
                isFrom = false;
                return;
            }

            var courseVector = MagneticCourseToHorizontalVector(selectedCourseDeg, magneticDeclinationDeg);
            var rightOfCourse = Vector3.Cross(Vector3.up, courseVector).normalized;

            var dotForward = Vector3.Dot(horizontalToStation, courseVector);
            var dotRight = Vector3.Dot(horizontalToStation, rightOfCourse);

            courseDeviationDeg = Mathf.Atan2(dotRight, Mathf.Abs(dotForward)) * Mathf.Rad2Deg;
            isValid = true;
            isTo = dotForward >= 0.0f;
            isFrom = dotForward < 0.0f;
        }

        /// <summary>
        /// 计算 ADF (NDB) 磁方位、相对方位与信号有效性。
        /// </summary>
        public static void ComputeAdf(
            Transform receiverTransform,
            Vector3 antennaPosition,
            Vector3 ndbPosition,
            float magneticDeclinationDeg,
            out float magneticBearingDeg,
            out float relativeBearingDeg,
            out bool isValid)
        {
            var toStation = ndbPosition - antennaPosition;
            var distanceMeters = toStation.magnitude;

            if (distanceMeters < 1e-3f || distanceMeters > AdfMaxRangeMeters)
            {
                magneticBearingDeg = 0.0f;
                relativeBearingDeg = 0.0f;
                isValid = false;
                return;
            }

            var horizontalToStation = new Vector3(toStation.x, 0.0f, toStation.z);
            magneticBearingDeg = HorizontalVectorToMagneticBearing(horizontalToStation, magneticDeclinationDeg);
            relativeBearingDeg = ComputeRelativeBearingDeg(receiverTransform, toStation);
            isValid = true;
        }
    }
}
