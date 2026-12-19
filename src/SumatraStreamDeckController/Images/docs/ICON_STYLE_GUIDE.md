# Icon style guide

How the plugin's icons are drawn, so new ones match the existing set. All icons are hand-written SVG; open one of
the existing files next to this guide when drawing a new one.

## Files

| Kind | File | Used for |
|---|---|---|
| Key | `key/<name>.svg` | A key's image and its icon in Stream Deck's action list |
| Key, inactive state | `key/<name>_off.svg` | The grey second image of a key that shows a state |
| Dial | `dial/<name>_dial.svg` | A dial's touch-strip icon and its action-list icon |
| Plugin | `plugin/sumatra.svg` | Source of the plugin icon; rendered to `sumatra.png`, `sumatra@2x.png` and `sumatra.ico` |
| Category | `plugin/category.svg` | The plugin's category in the action list |

`manifest.json` names images without their extension (`Images/key/next_page`); Stream Deck picks the SVG. Names are
lowercase with underscores, and say what the action does (`next_page`, `book_view`), not what the icon shows.

Only the plugin icon needs raster files. After changing `plugin/sumatra.svg`, run
`tools/Build-PluginIcons.ps1` and commit the PNGs and the ICO it writes. The `docs` and `tools` folders, the SVG
source and the ICO are not copied into the plugin.

## Canvas

- Keys and dials: `viewBox="0 0 144 144"`, `width="144" height="144"`. Stream Deck shows keys at 72 px (144 px on
  high-density decks), so a 1-unit detail is half a pixel on most decks: keep details 4 units or more.
- Category: `viewBox="0 0 28 28"`, `width="28" height="28"`.
- Keep the glyph inside about 18 to 126 on both axes, so it doesn't touch the tile's border.

## Colours

| Role | Value |
|---|---|
| Tile gradient (top-left to bottom-right) | `#4a3a0c` to `#16130a` |
| Tile border | `#e0b52b`, opacity 0.5 |
| Outlines and main shapes | `#ffffff` |
| Secondary lines (text on a page) | `#ffffff`, opacity 0.4 |
| Accent: direction, the thing that changes, the active part | `#f5c84a` |
| Inactive tile gradient | `#2f2f35` to `#151518` |
| Inactive tile border | `#8a8a94`, opacity 0.45 |
| Inactive glyph (every part, accent included) | `#8a8a94` |

Use the accent for one idea per icon: the chevron that gives the direction, the page being turned, the tab being
switched to, the page number. Everything else is white.

## The key tile

Every key icon starts with this tile; the glyph follows it in the same `<svg>`:

```xml
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <defs>
    <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#4a3a0c"/>
      <stop offset="1" stop-color="#16130a"/>
    </linearGradient>
  </defs>
  <rect width="144" height="144" rx="26" fill="url(#bg)"/>
  <rect x="1.5" y="1.5" width="141" height="141" rx="24.5" fill="none" stroke="#e0b52b" stroke-opacity=".5" stroke-width="3"/>
  <!-- glyph -->
</svg>
```

The plugin icon uses the same tile. Dial icons have **no tile**: they sit on the touch strip's black background, so
they are the glyph alone on a transparent canvas.

## Strokes

| Element | Width |
|---|---|
| Outlines (pages, tabs, windows) | 5 |
| Secondary lines (text on a page) | 4 to 5, round caps |
| Page numbers | 6, round caps and joins |
| Chevrons and arrows | 8 (9 for the bold file chevrons), round caps and joins |
| Dial glyphs | 6 to 7, as they are shown smaller |
| Category icon | 1.6 |

Outlines use `stroke-linejoin="round"`; pages drawn as `<rect>` get `rx="3"`. Filled accent shapes (a folded corner,
a selected tab) get a stroke of the same colour, width 4 to 5, so their corners round like the outlines.

## Shapes that carry meaning

Icons for related actions differ by shape first, so they can be told apart at a glance and without colour:

| Group | Shape |
|---|---|
| Pages | A sheet with faint text lines and a folded accent corner on the side it turns towards, with a single chevron on that side |
| First / last page | A page with an accent bar and chevron on the side it jumps to |
| Files | Two bold accent chevrons with a white bar (skip to the next or previous) |
| Tabs | A row of three tabs on a window; the tab being switched to is filled with the accent, with a chevron on its side |
| Page layouts | The pages as outlines, numbered (see below) |
| Zoom | A magnifier with an accent plus |

Previous and next are mirror images of each other.

## Numbers in icons

Icons contain no text: the user can name a key with Stream Deck's title. There is one exception: the page-layout
icons (Single Page, Facing and Book View) and Manga Mode show page numbers 1 and 2, because the order and pairing
of the pages is what tells those layouts apart. The digits are drawn as strokes (width 6, accent colour), never as
`<text>`, so they look the same everywhere.

## Two-state keys

A key that shows a state (the page-layout keys) has two images:

- **Active**: the normal icon, `key/<name>.svg`.
- **Inactive**: `key/<name>_off.svg`, the same glyph with the inactive tile and every part of the glyph in
  `#8a8a94`. Nothing is added or removed: no slash or cross, as an inactive layout is simply not selected.

In `manifest.json` the inactive image is state 0 and the active one state 1.

## Checking an icon

Open the SVG in a browser at 72 px and at 144 px, next to a few existing icons on a dark background. It should be
recognisable at 72 px and match the others' weight. For dial icons, check it on black.
