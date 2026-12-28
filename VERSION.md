# Change log (version history)

### main
- Initial open-source replication package for ClearLens (CHI'27 VR probe study on deceptive patterns in physical retail; Unity 6000.2.12f1 / Meta Quest 3).
- Includes all 12 deceptive-pattern scenarios and perceptual interventions, Control Panel and Cart Editor tools, localization (`en`, `zh-Hans`), NavMesh, and EditMode tests.

## TODO
- Add paper publication link, camera-ready PDF, BibTeX, and full author list upon publication.
- Fill in personal website and private project folder links in `README.md`.

## Known issues/limitations
- Commercial Unity Asset Store package **Modern Supermarket v1.1** is required and must be purchased/imported separately (see `README.md` for setup and material patching). **Easy Performant Outline v3.6.2** is optional; built-in fallback outlines are used when absent.
- Baked lightmaps are excluded and must be regenerated locally after importing Modern Supermarket.
- Control Panel and Cart windows are Unity Editor tools; study sessions run in the Editor over Quest Link rather than as standalone Android builds.
- Intervention overlay opacity in this release is unified to `0.75` as reported in the paper (the original study build used `0.90` for cards/dimming, `0.80` for dimmed buttons, and `0.70` for the floor path).
