using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.CockpitVisuals
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.CockpitMotionController)]
    public class CockpitMotionController : AbstractAvionicsBusClient
    {
        [HideInInspector] public Transform[] bones;
        [HideInInspector] public Vector3[] boneRestPositions;
        [HideInInspector] public Quaternion[] boneRestRotations;
        [HideInInspector] public Vector3[] boneRestScales;
        [HideInInspector] public int[] boneTrackRefOffsets;
        [HideInInspector] public int[] boneTrackRefCounts;
        [HideInInspector] public int[] boneTrackRefMotionIndices;
        [HideInInspector] public int[] boneTrackRefTrackIndices;

        [HideInInspector] public string[] motionIds;
        [HideInInspector] public byte[] driveModes;
        [HideInInspector] public byte[] busTypes;
        [HideInInspector] public int[] busDataIds;
        [HideInInspector] public byte[] vector3Axes;
        [HideInInspector] public float[] inMins;
        [HideInInspector] public float[] inMaxs;
        [HideInInspector] public float[] outMins;
        [HideInInspector] public float[] outMaxs;
        [HideInInspector] public float[] neutralValues;
        [HideInInspector] public float[] smoothSpeeds;
        [HideInInspector] public float[] pulseUpDurations;
        [HideInInspector] public float[] pulseDownDurations;
        [HideInInspector] public float[] rotaryStepsPerCycle;
        [HideInInspector] public int[] discreteOffsets;
        [HideInInspector] public int[] discreteCounts;
        [HideInInspector] public int[] discreteInputValues;
        [HideInInspector] public float[] discreteOutputValues;
        [HideInInspector] public int[] curveOffsets;
        [HideInInspector] public int[] curveCounts;
        [HideInInspector] public float[] curveInputValues;
        [HideInInspector] public float[] curveOutputValues;
        [HideInInspector] public int[] motionTrackOffsets;
        [HideInInspector] public int[] motionTrackCounts;

        [HideInInspector] public int[] subscribedBoolIds;
        [HideInInspector] public int[] subscribedIntIds;
        [HideInInspector] public int[] subscribedByteIds;
        [HideInInspector] public int[] subscribedFloatIds;
        [HideInInspector] public int[] subscribedLocalEventIds;
        [HideInInspector] public int[] subscribedOwnerEventIds;
        [HideInInspector] public int[] continuousMotionIndices;
        [HideInInspector] public int[] infrequentMotionIndices;
        [HideInInspector] public int[] localEventMotionIndices;
        [HideInInspector] public int[] ownerEventMotionIndices;

        [HideInInspector] public int[] trackBoneIndices;
        [HideInInspector] public int[] trackChannels;
        [HideInInspector] public int[] trackKeyOffsets;
        [HideInInspector] public int[] trackKeyCounts;
        [HideInInspector] public float[] keyTimes;
        [HideInInspector] public Vector3[] keyDisplacements;
        [HideInInspector] public Quaternion[] keyRotations;
        [HideInInspector] public Vector3[] keyScaleFactors;

        [NonSerialized] private float[] _currentValues;
        [NonSerialized] private float[] _targetValues;
        [NonSerialized] private float[] _lastBusValues;
        [NonSerialized] private byte[] _pulsePhases;
        [NonSerialized] private float[] _pulsePeaks;
        [NonSerialized] private bool[] _isActiveAnim;
        [NonSerialized] private int[] _activeAnimQueue;
        [NonSerialized] private int _activeAnimCount;
        [NonSerialized] private bool[] _boneDirty;
        [NonSerialized] private int[] _dirtyBoneQueue;
        [NonSerialized] private int _dirtyBoneCount;
        [NonSerialized] private bool _infrequentDirty;
        [NonSerialized] private bool _busReady;
        [NonSerialized] private bool _pulsesArmed;
        [NonSerialized] private bool _postStartDone;
        [NonSerialized] private bool _mappedFound;

        protected override void _OnAvionicsBusStart()
        {
            InitializeRuntimeState();
            SubscribeInfrequentBusIds();
            _busReady = true;
            _pulsesArmed = false;
            _postStartDone = false;
            SyncInitialState();
        }

        protected override void _OnAvionicsBusPostStart()
        {
            if (!_busReady)
            {
                return;
            }

            SyncInitialState();
            _postStartDone = true;
        }

        public void _OnInfrequentBusChanged()
        {
            _infrequentDirty = true;
        }

        public void _OnLocalEvent()
        {
            if (!_busReady || !_pulsesArmed || _avionicsBus == null) return;
            TriggerEventPulses(localEventMotionIndices, _avionicsBus.lastLocalEventId);
        }

        public void _OnOwnerEvent()
        {
            if (!_busReady || !_pulsesArmed || _avionicsBus == null) return;
            TriggerEventPulses(ownerEventMotionIndices, _avionicsBus.lastOwnerEventId);
        }

        private void TriggerEventPulses(int[] motionIndices, int eventId)
        {
            if (motionIndices == null || eventId < 0) return;

            int count = motionIndices.Length;
            for (int i = 0; i < count; i++)
            {
                int m = motionIndices[i];
                if (busDataIds[m] == eventId)
                {
                    StartPulse(m, outMaxs[m]);
                }
            }
        }

        private void LateUpdate()
        {
            if (!_busReady)
            {
                return;
            }

            if (_postStartDone && !_pulsesArmed)
            {
                _pulsesArmed = true;
            }

            bool hasContinuous = continuousMotionIndices != null && continuousMotionIndices.Length > 0;
            if (!hasContinuous && !_infrequentDirty && _activeAnimCount == 0 && _dirtyBoneCount == 0)
            {
                return;
            }

            float dt = Time.deltaTime;

            if (hasContinuous)
            {
                ProcessContinuousMotions(dt);
            }

            if (_infrequentDirty)
            {
                _infrequentDirty = false;
                ProcessInfrequentMotions();
            }

            if (_activeAnimCount > 0)
            {
                ProcessActiveAnimations(dt);
            }

            if (_dirtyBoneCount > 0)
            {
                ApplyDirtyBones();
            }
        }

        public int _FindMotionSlot(string motionId)
        {
            if (motionIds == null || string.IsNullOrEmpty(motionId))
            {
                return -1;
            }

            int count = motionIds.Length;
            for (int i = 0; i < count; i++)
            {
                if (motionIds[i] == motionId)
                {
                    return i;
                }
            }

            return -1;
        }

        public void _TriggerPulse(int slot)
        {
            if (_currentValues == null || slot < 0 || slot >= _currentValues.Length)
            {
                return;
            }

            StartPulse(slot, outMaxs[slot]);
        }

        public void _TriggerPulseTo(int slot, float peakValue)
        {
            if (_currentValues == null || slot < 0 || slot >= _currentValues.Length)
            {
                return;
            }

            StartPulse(slot, peakValue);
        }

        public void _SetManualTarget(int slot, float normalizedValue)
        {
            if (_currentValues == null || slot < 0 || slot >= _currentValues.Length)
            {
                return;
            }

            float target = Mathf.Clamp01(normalizedValue);
            _targetValues[slot] = target;
            _pulsePhases[slot] = 0;

            if (smoothSpeeds[slot] <= 0f)
            {
                DequeueActiveAnim(slot);
                if (Mathf.Abs(_currentValues[slot] - target) > 1e-5f)
                {
                    _currentValues[slot] = target;
                    MarkMotionBonesDirty(slot);
                }
            }
            else
            {
                EnqueueActiveAnim(slot);
            }
        }

        public void _SetManualImmediate(int slot, float normalizedValue)
        {
            if (_currentValues == null || slot < 0 || slot >= _currentValues.Length)
            {
                return;
            }

            float value = Mathf.Clamp01(normalizedValue);
            _currentValues[slot] = value;
            _targetValues[slot] = value;
            _pulsePhases[slot] = 0;
            DequeueActiveAnim(slot);
            MarkMotionBonesDirty(slot);
            ApplyDirtyBones();
        }

        public float _GetCurrentValue(int slot)
        {
            if (_currentValues == null || slot < 0 || slot >= _currentValues.Length)
            {
                return 0f;
            }

            return _currentValues[slot];
        }

        private void InitializeRuntimeState()
        {
            int motionCount = motionIds != null ? motionIds.Length : 0;
            int boneCount = bones != null ? bones.Length : 0;

            _currentValues = new float[motionCount];
            _targetValues = new float[motionCount];
            _lastBusValues = new float[motionCount];
            _pulsePhases = new byte[motionCount];
            _pulsePeaks = new float[motionCount];
            _isActiveAnim = new bool[motionCount];
            _activeAnimQueue = new int[motionCount];
            _activeAnimCount = 0;

            _boneDirty = new bool[boneCount];
            _dirtyBoneQueue = new int[boneCount];
            _dirtyBoneCount = 0;
            _infrequentDirty = false;
        }

        private void SubscribeInfrequentBusIds()
        {
            if (subscribedBoolIds != null)
            {
                for (int i = 0; i < subscribedBoolIds.Length; i++)
                {
                    int id = subscribedBoolIds[i];
                    if (id >= 0)
                    {
                        _SubscribeBool((AvionicsBusBoolDataIds)id, nameof(_OnInfrequentBusChanged));
                    }
                }
            }

            if (subscribedIntIds != null)
            {
                for (int i = 0; i < subscribedIntIds.Length; i++)
                {
                    int id = subscribedIntIds[i];
                    if (id >= 0)
                    {
                        _SubscribeInt((AvionicsBusIntDataIds)id, nameof(_OnInfrequentBusChanged));
                    }
                }
            }

            if (subscribedByteIds != null)
            {
                for (int i = 0; i < subscribedByteIds.Length; i++)
                {
                    int id = subscribedByteIds[i];
                    if (id >= 0)
                    {
                        _SubscribeByte((AvionicsBusByteDataIds)id, nameof(_OnInfrequentBusChanged));
                    }
                }
            }

            if (subscribedFloatIds != null)
            {
                for (int i = 0; i < subscribedFloatIds.Length; i++)
                {
                    int id = subscribedFloatIds[i];
                    if (id >= 0)
                    {
                        _SubscribeFloat((AvionicsBusFloatDataIds)id, nameof(_OnInfrequentBusChanged));
                    }
                }
            }

            if (subscribedLocalEventIds != null)
            {
                for (int i = 0; i < subscribedLocalEventIds.Length; i++)
                {
                    int id = subscribedLocalEventIds[i];
                    if (id >= 0)
                    {
                        _SubscribeLocalEvent((AvionicsBusLocalEventIds)id, nameof(_OnLocalEvent));
                    }
                }
            }

            if (subscribedOwnerEventIds != null)
            {
                for (int i = 0; i < subscribedOwnerEventIds.Length; i++)
                {
                    int id = subscribedOwnerEventIds[i];
                    if (id >= 0)
                    {
                        _SubscribeOwnerEvent((AvionicsBusOwnerEventIds)id, nameof(_OnOwnerEvent));
                    }
                }
            }
        }

        private void SyncInitialState()
        {
            int motionCount = _currentValues.Length;
            for (int m = 0; m < motionCount; m++)
            {
                _isActiveAnim[m] = false;
                _pulsePhases[m] = 0;
                _pulsePeaks[m] = neutralValues[m];

                byte busType = busTypes[m];
                int dataId = busDataIds[m];
                float busVal = 0f;
                bool isEventBus = busType == CockpitMotionBusTypes.LocalEvent || busType == CockpitMotionBusTypes.OwnerEvent;
                bool hasBus = busType != CockpitMotionBusTypes.None && !isEventBus && dataId >= 0;
                if (hasBus)
                {
                    busVal = ReadBusAsFloat(busType, dataId, vector3Axes[m]);
                }

                _lastBusValues[m] = busVal;

                byte mode = driveModes[m];
                float neutral = neutralValues[m];
                if (mode == CockpitMotionDriveModes.Continuous)
                {
                    float mapped = hasBus
                        ? MapContinuous(m, busVal)
                        : neutral;
                    _currentValues[m] = mapped;
                    _targetValues[m] = mapped;
                }
                else if (mode == CockpitMotionDriveModes.DiscreteState)
                {
                    if (hasBus)
                    {
                        float mapped = MapDiscreteOrLinear(m, busVal);
                        if (_mappedFound)
                        {
                            _currentValues[m] = mapped;
                            _targetValues[m] = mapped;
                        }
                        else
                        {
                            _currentValues[m] = neutral;
                            _targetValues[m] = neutral;
                        }
                    }
                    else
                    {
                        _currentValues[m] = neutral;
                        _targetValues[m] = neutral;
                    }
                }
                else
                {
                    _currentValues[m] = neutral;
                    _targetValues[m] = neutral;
                }
            }

            _activeAnimCount = 0;
            _infrequentDirty = false;
            MarkAllBonesDirty();
            ApplyDirtyBones();
        }

        private void ProcessContinuousMotions(float dt)
        {
            int count = continuousMotionIndices.Length;
            for (int i = 0; i < count; i++)
            {
                int m = continuousMotionIndices[i];
                byte busType = busTypes[m];
                int dataId = busDataIds[m];
                if (busType == CockpitMotionBusTypes.None || dataId < 0)
                {
                    continue;
                }

                float val = ReadBusAsFloat(busType, dataId, vector3Axes[m]);
                _lastBusValues[m] = val;

                float target = MapContinuous(m, val);
                _targetValues[m] = target;

                float cur = _currentValues[m];
                float speed = smoothSpeeds[m];
                float next = speed > 0f ? Mathf.MoveTowards(cur, target, speed * dt) : target;

                if (Mathf.Abs(next - cur) > 1e-5f)
                {
                    _currentValues[m] = next;
                    MarkMotionBonesDirty(m);
                }
            }
        }

        private void ProcessInfrequentMotions()
        {
            if (infrequentMotionIndices == null)
            {
                return;
            }

            int count = infrequentMotionIndices.Length;
            for (int i = 0; i < count; i++)
            {
                int m = infrequentMotionIndices[i];
                byte busType = busTypes[m];
                int dataId = busDataIds[m];
                if (busType == CockpitMotionBusTypes.None || dataId < 0)
                {
                    continue;
                }

                float val = ReadBusAsFloat(busType, dataId, vector3Axes[m]);
                float prev = _lastBusValues[m];
                if (Mathf.Abs(val - prev) <= 1e-5f)
                {
                    continue;
                }

                _lastBusValues[m] = val;
                byte mode = driveModes[m];

                if (mode == CockpitMotionDriveModes.DiscreteState)
                {
                    float target = MapDiscreteOrLinear(m, val);
                    if (_mappedFound)
                    {
                        _targetValues[m] = target;
                        _pulsePhases[m] = 0;
                        if (smoothSpeeds[m] <= 0f)
                        {
                            DequeueActiveAnim(m);
                            if (Mathf.Abs(_currentValues[m] - target) > 1e-5f)
                            {
                                _currentValues[m] = target;
                                MarkMotionBonesDirty(m);
                            }
                        }
                        else
                        {
                            EnqueueActiveAnim(m);
                        }
                    }
                }
                else if (mode == CockpitMotionDriveModes.MomentaryPulse)
                {
                    if (_pulsesArmed)
                    {
                        StartPulse(m, outMaxs[m]);
                    }
                }
                else if (mode == CockpitMotionDriveModes.RotaryIncremental)
                {
                    float steps = rotaryStepsPerCycle[m];
                    if (Mathf.Abs(steps) > 1e-5f)
                    {
                        float target = Mathf.Repeat(_targetValues[m] + (val - prev) / steps, 1f);
                        _targetValues[m] = target;
                        _pulsePhases[m] = 0;
                        if (smoothSpeeds[m] <= 0f)
                        {
                            DequeueActiveAnim(m);
                            if (Mathf.Abs(_currentValues[m] - target) > 1e-5f)
                            {
                                _currentValues[m] = target;
                                MarkMotionBonesDirty(m);
                            }
                        }
                        else
                        {
                            EnqueueActiveAnim(m);
                        }
                    }
                }
            }
        }

        private void ProcessActiveAnimations(float dt)
        {
            int q = 0;
            while (q < _activeAnimCount)
            {
                int m = _activeAnimQueue[q];
                byte phase = _pulsePhases[m];
                float cur = _currentValues[m];
                float next = cur;
                bool finished = false;

                if (phase == 1)
                {
                    float peak = _pulsePeaks[m];
                    float dist = Mathf.Abs(peak - neutralValues[m]);
                    float upDuration = Mathf.Max(0.001f, pulseUpDurations[m]);
                    float rate = dist > 1e-5f ? dist / upDuration : 1e6f;
                    next = Mathf.MoveTowards(cur, peak, rate * dt);
                    if (Mathf.Abs(next - peak) <= 1e-5f)
                    {
                        next = peak;
                        _pulsePhases[m] = 2;
                    }
                }
                else if (phase == 2)
                {
                    float neutral = neutralValues[m];
                    float dist = Mathf.Abs(_pulsePeaks[m] - neutral);
                    float downDuration = Mathf.Max(0.001f, pulseDownDurations[m]);
                    float rate = dist > 1e-5f ? dist / downDuration : 1e6f;
                    next = Mathf.MoveTowards(cur, neutral, rate * dt);
                    if (Mathf.Abs(next - neutral) <= 1e-5f)
                    {
                        next = neutral;
                        _pulsePhases[m] = 0;
                        finished = true;
                    }
                }
                else
                {
                    float target = _targetValues[m];
                    float speed = smoothSpeeds[m];
                    if (speed <= 0f)
                    {
                        next = target;
                        finished = true;
                    }
                    else if (driveModes[m] == CockpitMotionDriveModes.RotaryIncremental)
                    {
                        float delta = target - cur;
                        if (delta > 0.5f)
                        {
                            delta -= 1f;
                        }
                        else if (delta < -0.5f)
                        {
                            delta += 1f;
                        }

                        float maxStep = speed * dt;
                        if (Mathf.Abs(delta) <= maxStep)
                        {
                            next = target;
                            finished = true;
                        }
                        else
                        {
                            float signedStep = delta >= 0f ? maxStep : -maxStep;
                            next = Mathf.Repeat(cur + signedStep, 1f);
                        }
                    }
                    else
                    {
                        next = Mathf.MoveTowards(cur, target, speed * dt);
                        if (Mathf.Abs(next - target) <= 1e-5f)
                        {
                            next = target;
                            finished = true;
                        }
                    }
                }

                if (Mathf.Abs(next - cur) > 1e-5f || finished)
                {
                    _currentValues[m] = next;
                    MarkMotionBonesDirty(m);
                }

                if (finished)
                {
                    _isActiveAnim[m] = false;
                    _activeAnimCount--;
                    _activeAnimQueue[q] = _activeAnimQueue[_activeAnimCount];
                }
                else
                {
                    q++;
                }
            }
        }

        private void ApplyDirtyBones()
        {
            if (bones == null || boneRestPositions == null)
            {
                _dirtyBoneCount = 0;
                return;
            }

            for (int i = 0; i < _dirtyBoneCount; i++)
            {
                int b = _dirtyBoneQueue[i];
                _boneDirty[b] = false;

                Transform bone = bones[b];
                if (bone == null)
                {
                    continue;
                }

                Vector3 pos = boneRestPositions[b];
                Quaternion rot = boneRestRotations[b];
                Vector3 scale = boneRestScales[b];

                int refStart = boneTrackRefOffsets[b];
                int refCount = boneTrackRefCounts[b];
                for (int r = 0; r < refCount; r++)
                {
                    int refIdx = refStart + r;
                    int m = boneTrackRefMotionIndices[refIdx];
                    int t = boneTrackRefTrackIndices[refIdx];

                    int keyCount = trackKeyCounts[t];
                    if (keyCount <= 0)
                    {
                        continue;
                    }

                    int keyStart = trackKeyOffsets[t];
                    int ch = trackChannels[t];
                    float sampleTime = Mathf.Clamp01(_currentValues[m]);

                    int idxA;
                    int idxB;
                    float f;

                    if (keyCount == 1)
                    {
                        idxA = keyStart;
                        idxB = keyStart;
                        f = 0f;
                    }
                    else if (keyCount == 2)
                    {
                        idxA = keyStart;
                        idxB = keyStart + 1;
                        f = Mathf.InverseLerp(keyTimes[idxA], keyTimes[idxB], sampleTime);
                    }
                    else
                    {
                        int last = keyStart + keyCount - 1;
                        if (sampleTime <= keyTimes[keyStart])
                        {
                            idxA = keyStart;
                            idxB = keyStart;
                            f = 0f;
                        }
                        else if (sampleTime >= keyTimes[last])
                        {
                            idxA = last;
                            idxB = last;
                            f = 0f;
                        }
                        else
                        {
                            int lo = keyStart;
                            int hi = last;
                            while (hi - lo > 1)
                            {
                                int mid = (lo + hi) >> 1;
                                if (keyTimes[mid] <= sampleTime)
                                {
                                    lo = mid;
                                }
                                else
                                {
                                    hi = mid;
                                }
                            }

                            idxA = lo;
                            idxB = hi;
                            f = Mathf.InverseLerp(keyTimes[idxA], keyTimes[idxB], sampleTime);
                        }
                    }

                    if ((ch & 1) != 0)
                    {
                        pos += Vector3.LerpUnclamped(keyDisplacements[idxA], keyDisplacements[idxB], f);
                    }

                    if ((ch & 2) != 0)
                    {
                        rot = rot * Quaternion.LerpUnclamped(keyRotations[idxA], keyRotations[idxB], f);
                    }

                    if ((ch & 4) != 0)
                    {
                        scale = Vector3.Scale(scale, Vector3.LerpUnclamped(keyScaleFactors[idxA], keyScaleFactors[idxB], f));
                    }
                }

                bone.localPosition = pos;
                bone.localRotation = rot;
                bone.localScale = scale;
            }

            _dirtyBoneCount = 0;
        }

        private void StartPulse(int slot, float peakValue)
        {
            _pulsePeaks[slot] = Mathf.Clamp01(peakValue);
            _pulsePhases[slot] = 1;
            EnqueueActiveAnim(slot);
        }

        private void EnqueueActiveAnim(int slot)
        {
            if (_isActiveAnim[slot])
            {
                return;
            }

            _isActiveAnim[slot] = true;
            _activeAnimQueue[_activeAnimCount] = slot;
            _activeAnimCount++;
        }

        private void DequeueActiveAnim(int slot)
        {
            if (!_isActiveAnim[slot])
            {
                return;
            }

            for (int i = 0; i < _activeAnimCount; i++)
            {
                if (_activeAnimQueue[i] == slot)
                {
                    _isActiveAnim[slot] = false;
                    _activeAnimCount--;
                    _activeAnimQueue[i] = _activeAnimQueue[_activeAnimCount];
                    return;
                }
            }

            _isActiveAnim[slot] = false;
        }

        private void MarkAllBonesDirty()
        {
            if (_boneDirty == null)
            {
                return;
            }

            int count = _boneDirty.Length;
            for (int b = 0; b < count; b++)
            {
                if (!_boneDirty[b])
                {
                    _boneDirty[b] = true;
                    _dirtyBoneQueue[_dirtyBoneCount] = b;
                    _dirtyBoneCount++;
                }
            }
        }

        private void MarkMotionBonesDirty(int motionIndex)
        {
            if (motionTrackOffsets == null || _boneDirty == null)
            {
                return;
            }

            int start = motionTrackOffsets[motionIndex];
            int count = motionTrackCounts[motionIndex];
            for (int i = 0; i < count; i++)
            {
                int b = trackBoneIndices[start + i];
                if (b >= 0 && b < _boneDirty.Length && !_boneDirty[b])
                {
                    _boneDirty[b] = true;
                    _dirtyBoneQueue[_dirtyBoneCount] = b;
                    _dirtyBoneCount++;
                }
            }
        }

        private float ReadBusAsFloat(byte busType, int dataId, byte axis)
        {
            if (busType == CockpitMotionBusTypes.Bool)
            {
                return _ReadBool((AvionicsBusBoolDataIds)dataId) ? 1f : 0f;
            }

            if (busType == CockpitMotionBusTypes.Int)
            {
                return _ReadInt((AvionicsBusIntDataIds)dataId);
            }

            if (busType == CockpitMotionBusTypes.Byte)
            {
                return _ReadByte((AvionicsBusByteDataIds)dataId);
            }

            if (busType == CockpitMotionBusTypes.Float)
            {
                return _ReadFloat((AvionicsBusFloatDataIds)dataId);
            }

            if (busType == CockpitMotionBusTypes.Vector3)
            {
                Vector3 v = _ReadVector3((AvionicsBusVector3DataIds)dataId);
                if (axis == CockpitMotionVector3Axes.Y)
                {
                    return v.y;
                }

                if (axis == CockpitMotionVector3Axes.Z)
                {
                    return v.z;
                }

                return v.x;
            }

            return 0f;
        }

        private float MapDiscreteOrLinear(int motionIndex, float busVal)
        {
            int count = discreteCounts[motionIndex];
            if (count > 0)
            {
                int start = discreteOffsets[motionIndex];
                int intVal = Mathf.RoundToInt(busVal);
                for (int i = 0; i < count; i++)
                {
                    int idx = start + i;
                    if (discreteInputValues[idx] == intVal)
                    {
                        _mappedFound = true;
                        return discreteOutputValues[idx];
                    }
                }

                _mappedFound = false;
                return _targetValues[motionIndex];
            }

            _mappedFound = true;
            return MapLinear(busVal, inMins[motionIndex], inMaxs[motionIndex], outMins[motionIndex], outMaxs[motionIndex]);
        }

        private float MapContinuous(int motionIndex, float value)
        {
            if (curveCounts != null && motionIndex < curveCounts.Length && curveCounts[motionIndex] >= 2)
            {
                int start = curveOffsets[motionIndex];
                int last = start + curveCounts[motionIndex] - 1;
                if (value <= curveInputValues[start])
                {
                    return curveOutputValues[start];
                }

                if (value >= curveInputValues[last])
                {
                    return curveOutputValues[last];
                }

                for (int i = start; i < last; i++)
                {
                    if (value <= curveInputValues[i + 1])
                    {
                        float f = Mathf.InverseLerp(curveInputValues[i], curveInputValues[i + 1], value);
                        return Mathf.Lerp(curveOutputValues[i], curveOutputValues[i + 1], f);
                    }
                }

                return curveOutputValues[last];
            }

            return MapLinear(value, inMins[motionIndex], inMaxs[motionIndex], outMins[motionIndex], outMaxs[motionIndex]);
        }

        private float MapLinear(float value, float inMin, float inMax, float outMin, float outMax)
        {
            float denom = inMax - inMin;
            if (Mathf.Abs(denom) <= 1e-6f)
            {
                return outMin;
            }

            float t = Mathf.Clamp01((value - inMin) / denom);
            return Mathf.Lerp(outMin, outMax, t);
        }
    }
}
