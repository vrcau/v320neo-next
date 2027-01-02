using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdMapOverlaySection : UdonSharpBehaviour
    {
        public const int PoolSize = 32;

        // Navaid capability bit flags matching VirtualCNS.NavaidCapability
        private const uint CapNdb = 1u;
        private const uint CapVor = 2u;
        private const uint CapDme = 4u;
        private const uint CapIls = 8u;

        // Waypoint type values matching VirtualCNS.WaypointType
        private const uint WptTypeWaypoint = 0u;
        private const uint WptTypeAerodrome = 1u;
        private const uint WptTypeRnav = 2u;

        private const float MetersToNm = 0.0005399568f;

        [Header("Root & Fixed 32-Slot Pool")]
        public GameObject rootGo;
        public GameObject[] slotGos;
        public Transform[] slotTransforms;
        public Image[] slotIcons;
        public TextMeshProUGUI[] slotLabels;

        [Header("Atlas Sprites")]
        public Sprite sprVor;
        public Sprite sprVorDme;
        public Sprite sprDme;
        public Sprite sprNdb;
        public Sprite sprWpt;
        public Sprite sprArpt;

        private NdDataAdapter _data;
        private bool _initialized;
        private bool _lastRootActive;
        private bool[] _slotActive;
        private Vector2[] _slotPos;
        private string[] _slotText;
        private int[] _slotColorRgba;
        private int[] _slotSpriteId;

        private Color _colMagenta;
        private Color _colCyan;
        private Color _colWhite;
        private int[] _tunedIdx;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            if (_initialized) return;
            _initialized = true;

            _colMagenta = NdUiHelpers.GetLsMagenta();
            _colCyan = Color.cyan;
            _colWhite = Color.white;
            _tunedIdx = new int[3];

            _slotActive = new bool[PoolSize];
            _slotPos = new Vector2[PoolSize];
            _slotText = new string[PoolSize];
            _slotColorRgba = new int[PoolSize];
            _slotSpriteId = new int[PoolSize];
            _ResetCache();
        }

        public void _ResetCache()
        {
            if (!_initialized) return;
            for (int i = 0; i < PoolSize; i++)
            {
                _slotPos[i] = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
                _slotText[i] = null;
                _slotColorRgba[i] = 0;
                _slotSpriteId[i] = -1;
            }
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool showOverlay = active && _data.hdgValid && _data.centerMsgState == 0 && (_data.isRoseNav || _data.isArc);
            dirty |= NdUiHelpers.SetActiveIfChanged(rootGo, ref _lastRootActive, showOverlay, force);
            if (!showOverlay || slotGos == null) return dirty;

            int count = slotGos.Length < PoolSize ? slotGos.Length : PoolSize;
            int used = 0;

            bool isArc = _data.isArc;
            float rangeNm = _data.rangeNm > 1f ? _data.rangeNm : 20f;
            float pxPerNm = isArc
                ? (NdUiHelpers.ArcOuterRadiusPx / rangeNm)
                : (NdUiHelpers.RoseOuterRadiusPx / (0.5f * rangeNm));
            float centerX = isArc ? NdUiHelpers.ArcCx : 255.5f;
            float centerY = isArc ? NdUiHelpers.ArcCy : 255.5f;
            float maxR = isArc ? NdUiHelpers.ArcOuterRadiusPx : NdUiHelpers.RoseOuterRadiusPx;

            if (_data.useTestOverride && _data.testUseMapSymbolsOverride)
            {
                byte[] types = _data.testMapSymbolTypes;
                string[] idents = _data.testMapSymbolIdents;
                float[] xNms = _data.testMapSymbolXNm;
                float[] yNms = _data.testMapSymbolYNm;
                byte[] colors = _data.testMapSymbolColors;
                int n = types != null ? types.Length : 0;

                for (int i = 0; i < n && used < count; i++)
                {
                    float dxPx = xNms[i] * pxPerNm;
                    float dyPxTop = -yNms[i] * pxPerNm;
                    string ident = (idents != null && i < idents.Length && idents[i] != null) ? idents[i] : "";
                    if (!IsInsideClip(dxPx, dyPxTop, centerX, centerY, isArc, maxR, ident.Length)) continue;

                    float scrX = centerX + dxPx;
                    float scrY = centerY + dyPxTop;
                    byte cCode = (colors != null && i < colors.Length) ? colors[i] : (byte)0;
                    Color col = cCode == 1 ? _colCyan : (cCode == 2 ? _colWhite : _colMagenta);
                    dirty |= WriteSlot(used, scrX - 256f, 256f - scrY, (int)types[i], ident, col, force);
                    used++;
                }
            }
            else if (_data.localAircraftSettings != null)
            {
                NavaidDatabase db = _data.localAircraftSettings.RuntimeNavaidDatabase;
                if (db != null)
                {
                    float trueHdgRad = (_data.hdgDeg + db.magneticDeclination) * Mathf.Deg2Rad;
                    float cosH = Mathf.Cos(trueHdgRad);
                    float sinH = Mathf.Sin(trueHdgRad);
                    float acftX = _data.acftWorldX;
                    float acftZ = _data.acftWorldZ;

                    int v1Idx = _data.tunedVor1Idx;
                    int v2Idx = _data.tunedVor2Idx;
                    int a1Idx = _data.tunedAdf1Idx;

                    Transform[] nTfs = db.transforms;
                    uint[] nCaps = db.capabilities;
                    string[] nIdents = db.identities;
                    bool[] nHide = db.hideFromMaps;
                    int nCount = nTfs != null ? nTfs.Length : 0;
                    bool hasHide = nHide != null && nHide.Length == nCount;

                    // Pass 1: Tuned VOR1/VOR2/ADF1 in cyan #00FFFF (priority, no duplicates)
                    _tunedIdx[0] = v1Idx;
                    _tunedIdx[1] = v2Idx;
                    _tunedIdx[2] = a1Idx;
                    for (int t = 0; t < 3 && used < count; t++)
                    {
                        int idx = _tunedIdx[t];
                        if (idx < 0 || idx >= nCount) continue;
                        if (t > 0 && idx == _tunedIdx[0]) continue;
                        if (t > 1 && idx == _tunedIdx[1]) continue;
                        if (hasHide && nHide[idx]) continue;
                        Transform tf = nTfs[idx];
                        if (tf == null) continue;
                        uint cap = (nCaps != null && idx < nCaps.Length) ? nCaps[idx] : 0u;
                        int sprId = SpriteIdFromCapability(cap);
                        if (sprId < 0) continue;

                        Vector3 p = tf.position;
                        float dxPx;
                        float dyPxTop;
                        ProjectWorldToScreen(p.x - acftX, p.z - acftZ, cosH, sinH, pxPerNm, out dxPx, out dyPxTop);
                        string ident = (nIdents != null && idx < nIdents.Length && nIdents[idx] != null) ? nIdents[idx] : "";
                        if (!IsInsideClip(dxPx, dyPxTop, centerX, centerY, isArc, maxR, ident.Length)) continue;

                        dirty |= WriteSlot(used, centerX + dxPx - 256f, 256f - (centerY + dyPxTop), sprId, ident, _colCyan, force);
                        used++;
                    }

                    // Pass 2: Optional EFIS filter in EIS2 magenta #FF94FF
                    byte filter = _data.filterMode;
                    if (filter == (byte)NavigationDisplayFilter.VorDme)
                    {
                        for (int i = 0; i < nCount && used < count; i++)
                        {
                            if (i == v1Idx || i == v2Idx || i == a1Idx) continue;
                            if (hasHide && nHide[i]) continue;
                            uint cap = (nCaps != null && i < nCaps.Length) ? nCaps[i] : 0u;
                            if ((cap & CapIls) != 0u) continue;
                            if ((cap & (CapVor | CapDme)) == 0u) continue;
                            Transform tf = nTfs[i];
                            if (tf == null) continue;

                            Vector3 p = tf.position;
                            float dxPx;
                            float dyPxTop;
                            ProjectWorldToScreen(p.x - acftX, p.z - acftZ, cosH, sinH, pxPerNm, out dxPx, out dyPxTop);
                            string ident = (nIdents != null && i < nIdents.Length && nIdents[i] != null) ? nIdents[i] : "";
                            if (!IsInsideClip(dxPx, dyPxTop, centerX, centerY, isArc, maxR, ident.Length)) continue;

                            int sprId = SpriteIdFromCapability(cap);
                            dirty |= WriteSlot(used, centerX + dxPx - 256f, 256f - (centerY + dyPxTop), sprId, ident, _colMagenta, force);
                            used++;
                        }
                    }
                    else if (filter == (byte)NavigationDisplayFilter.Ndb)
                    {
                        for (int i = 0; i < nCount && used < count; i++)
                        {
                            if (i == v1Idx || i == v2Idx || i == a1Idx) continue;
                            if (hasHide && nHide[i]) continue;
                            uint cap = (nCaps != null && i < nCaps.Length) ? nCaps[i] : 0u;
                            if ((cap & CapNdb) == 0u) continue;
                            Transform tf = nTfs[i];
                            if (tf == null) continue;

                            Vector3 p = tf.position;
                            float dxPx;
                            float dyPxTop;
                            ProjectWorldToScreen(p.x - acftX, p.z - acftZ, cosH, sinH, pxPerNm, out dxPx, out dyPxTop);
                            string ident = (nIdents != null && i < nIdents.Length && nIdents[i] != null) ? nIdents[i] : "";
                            if (!IsInsideClip(dxPx, dyPxTop, centerX, centerY, isArc, maxR, ident.Length)) continue;

                            dirty |= WriteSlot(used, centerX + dxPx - 256f, 256f - (centerY + dyPxTop), 3, ident, _colMagenta, force);
                            used++;
                        }
                    }
                    else if (filter == (byte)NavigationDisplayFilter.Waypoint || filter == (byte)NavigationDisplayFilter.Airport)
                    {
                        Transform[] wTfs = db.waypointTransforms;
                        string[] wIdents = db.waypointIdentities;
                        uint[] wTypes = db.waypointTypes;
                        int wCount = wTfs != null ? wTfs.Length : 0;
                        bool wantArpt = filter == (byte)NavigationDisplayFilter.Airport;

                        for (int i = 0; i < wCount && used < count; i++)
                        {
                            uint wt = (wTypes != null && i < wTypes.Length) ? wTypes[i] : WptTypeWaypoint;
                            bool isArpt = wt == WptTypeAerodrome;
                            if (wantArpt != isArpt) continue;
                            Transform tf = wTfs[i];
                            if (tf == null) continue;

                            Vector3 p = tf.position;
                            float dxPx;
                            float dyPxTop;
                            ProjectWorldToScreen(p.x - acftX, p.z - acftZ, cosH, sinH, pxPerNm, out dxPx, out dyPxTop);
                            string ident = (wIdents != null && i < wIdents.Length && wIdents[i] != null) ? wIdents[i] : "";
                            if (!IsInsideClip(dxPx, dyPxTop, centerX, centerY, isArc, maxR, ident.Length)) continue;

                            int sprId = isArpt ? 5 : 4;
                            dirty |= WriteSlot(used, centerX + dxPx - 256f, 256f - (centerY + dyPxTop), sprId, ident, _colMagenta, force);
                            used++;
                        }
                    }
                    else if (filter == (byte)NavigationDisplayFilter.Constraint)
                    {
                        // TODO: implement CSTR altitude/speed constraint overlay when FMGC LNAV is wired
                    }
                }
            }

            // Hide unused pool slots
            for (int i = used; i < count; i++)
            {
                dirty |= NdUiHelpers.SetActiveIfChanged(slotGos[i], ref _slotActive[i], false, force);
            }

            return dirty;
        }

        private static void ProjectWorldToScreen(float dxM, float dzM, float cosH, float sinH, float pxPerNm, out float dxPx, out float dyPxTop)
        {
            // Rotate world (east=dxM, north=dzM) into heading-up aircraft frame
            float rightM = dxM * cosH - dzM * sinH;
            float fwdM = dxM * sinH + dzM * cosH;
            dxPx = rightM * MetersToNm * pxPerNm;
            dyPxTop = -fwdM * MetersToNm * pxPerNm;
        }

        private static bool IsInsideClip(float dxPx, float dyPxTop, float centerX, float centerY, bool isArc, float maxR, int identLen)
        {
            float rSq = dxPx * dxPx + dyPxTop * dyPxTop;
            if (rSq > maxR * maxR) return false;
            if (isArc)
            {
                float scrX = centerX + dxPx;
                float scrY = centerY + dyPxTop;
                float maxScrX = 500f;
                if (identLen > 0)
                {
                    float lblMax = 508f - 10f - identLen * 8f;
                    if (lblMax < maxScrX) maxScrX = lblMax;
                }
                if (scrX < 12f || scrX > maxScrX || scrY > 494f) return false;
                if (scrY > 440f && (scrX < 100f || scrX > 412f)) return false;
            }
            return true;
        }

        private static int SpriteIdFromCapability(uint cap)
        {
            bool hasVor = (cap & CapVor) != 0u;
            bool hasDme = (cap & CapDme) != 0u;
            bool hasNdb = (cap & CapNdb) != 0u;
            if (hasVor && hasDme) return 1; // vordme
            if (hasVor) return 0;           // vor
            if (hasDme) return 2;           // dme
            if (hasNdb) return 3;           // ndb
            return -1;
        }

        private Sprite GetSprite(int sprId)
        {
            if (sprId == 0) return sprVor;
            if (sprId == 1) return sprVorDme;
            if (sprId == 2) return sprDme;
            if (sprId == 3) return sprNdb;
            if (sprId == 4) return sprWpt;
            if (sprId == 5) return sprArpt;
            return sprVor;
        }

        private bool WriteSlot(int idx, float anchoredX, float anchoredY, int sprId, string ident, Color col, bool force)
        {
            bool dirty = false;
            dirty |= NdUiHelpers.SetActiveIfChanged(slotGos[idx], ref _slotActive[idx], true, force);
            dirty |= NdUiHelpers.SetLocalPosIfChanged(slotTransforms[idx], ref _slotPos[idx], anchoredX, anchoredY, force);

            Image icon = slotIcons[idx];
            TextMeshProUGUI lbl = slotLabels[idx];
            if (icon != null)
            {
                if (force || _slotSpriteId[idx] != sprId)
                {
                    _slotSpriteId[idx] = sprId;
                    Sprite sp = GetSprite(sprId);
                    icon.sprite = sp;
                    if (sp != null)
                    {
                        Rect r = sp.rect;
                        icon.rectTransform.sizeDelta = new Vector2(r.width, r.height);
                    }
                    dirty = true;
                }
                int packed = (Mathf.RoundToInt(col.r * 255f) << 24)
                           | (Mathf.RoundToInt(col.g * 255f) << 16)
                           | (Mathf.RoundToInt(col.b * 255f) << 8)
                           | Mathf.RoundToInt(col.a * 255f);
                if (force || _slotColorRgba[idx] != packed)
                {
                    icon.color = col;
                    if (lbl == null) _slotColorRgba[idx] = packed;
                    dirty = true;
                }
            }

            if (lbl != null)
            {
                dirty |= NdUiHelpers.SetTmpIfChanged(lbl, ref _slotText[idx], ident, force);
                dirty |= NdUiHelpers.SetTmpColorIfChanged(lbl, ref _slotColorRgba[idx], col, force);
            }
            return dirty;
        }
    }
}
