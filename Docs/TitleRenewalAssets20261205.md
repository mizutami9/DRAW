# Title asset record — 2026-12-05

## Generated asset

- Tool: built-in image_gen, through the **imagegen** skill.
- Final project file: Assets/Resources/UI/TitleRenewal/button-paper-v1.png.
- Original: 2172 × 724 RGBA; transparent background.
- Use: one independent button background, shared by five real Unity UI buttons through nine slicing and pastel tint. Text, icons, input and feedback are separate components.
- Unity retains the full original PNG. Runtime sprite rectangles remove transparent export padding without resampling. The fine graphite edge is imported at native resolution, without mipmaps or lossy texture compression.

Generation prompt:

> Use case: stylized-concept. Asset type: production Unity UI nine-slice button background, one individual asset for the indie drawing co-op game NICO DRAW. A single horizontal wide rounded rectangular paper button, front-on orthographic, about 4.5:1 aspect ratio, centered with generous transparent margin. Warm white ivory handmade notebook paper, subtle genuine colored-pencil grain within, clean consistent dark graphite pencil outline with very slight natural hand pressure and a delicate second pencil trace. The outline should be straight, aligned and confidently drawn, corners gently rounded, with no wobbly silhouette. Center area almost empty light warm ivory and neutral so Unity can tint it pastel green, blue or yellow. Restrained fine diagonal pencil shading along just the lower edge, very subtle. Commercial-quality hand-illustrated party game UI, tactile sketchbook quality, refined not preschool. No words, no letters, no numbers, no icons, no extra objects, no shadow outside the shape, no perspective, no scene. ONE BUTTON ONLY. Genuine transparent background. High resolution edges and finely resolved paper grain. Keep outline within the middle horizontal band and lots of transparent padding so it does not clip.

## Reused assets and rendering

- Assets/Art/UI/NICO_DROW.png: original brand logo. Sprite margins are trimmed at runtime; aspect ratio is maintained.
- The old full scrapbook frame is hidden on the renewed main title. Other screens retain their frames. Individual new ring sprites provide the title binding.
- Resources/StageDecorations/CrayonSet: cloud, mountain, grass, flower and star artwork.
- Existing platform, wooden box and jump-pad factory visuals/colliders.
- DoodleRuntimeAssets.GetTitleMenuIconSprite: existing group, globe, pencil, gear, exit and focus-arrow icon family.
- Existing Yomogi and localized font fallback/Arabic presentation, title BGM and button/gameplay sound system.

No generated image includes baked menu labels, characters, physics objects or functional controls. No whole-screen recreation of the concept image is used.
