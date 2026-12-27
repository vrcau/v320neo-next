"""Font resolver targeting the repository's bundled B612 / B612 Mono fonts."""

from __future__ import annotations

from pathlib import Path
from PIL import ImageFont

FONT_FILES = {
    "regular": "B612-Regular.ttf",
    "bold": "B612-Bold.ttf",
    "italic": "B612-Italic.ttf",
    "bold_italic": "B612-BoldItalic.ttf",
    "mono": "B612Mono-Regular.ttf",
    "mono_bold": "B612Mono-Bold.ttf",
}

DEFAULT_RELATIVE_FONT_DIR = Path(
    "src/Packages/org.vrcau.vpm.aircrafts.v320neo-next/Aircraft/Scripts/Systems/LegacyInstrument/Font"
)


def resolve_font_dir(repo_root: Path | None = None) -> Path:
    if repo_root is None:
        # tools/instrument-texgen/src/texgen/fonts.py -> repo root is 4 parents up
        repo_root = Path(__file__).resolve().parents[4]
    font_dir = repo_root / DEFAULT_RELATIVE_FONT_DIR
    if not font_dir.is_dir():
        raise FileNotFoundError(f"Bundled font directory not found: {font_dir}")
    return font_dir


def load_font(style: str, size_px: int, font_dir: Path | None = None) -> ImageFont.FreeTypeFont:
    filename = FONT_FILES.get(style)
    if filename is None:
        raise ValueError(f"Unknown font style {style!r}. Valid: {sorted(FONT_FILES)}")
    if font_dir is None:
        font_dir = resolve_font_dir()
    path = font_dir / filename
    if not path.is_file():
        raise FileNotFoundError(f"Font file not found: {path}")
    return ImageFont.truetype(str(path), size=max(1, int(round(size_px))))
