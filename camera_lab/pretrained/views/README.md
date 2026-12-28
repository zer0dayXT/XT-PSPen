# Paused Sol view comparison

Stopped at the player's request after 16 pans. Both completed views used the same zoom setting. The attempted wider view failed the geometry check before collecting any trials. The initial L2 and left movements positioned the scene, right-stick down changed the pitch between A and B, and the last L2 hold belongs to the unfinished wider view.

The [paired trials](trials.csv) use the measured coordinate of the blue planet with its path masked from all trackers, as in the [direct comparison](../README.md). Tilt is the ring fit's axis ratio. View A used the solar bounding box center. View B needed the outer limb to account for an overlapping fleet banner and reached the upper bound of the pitch search. These are approximate pose indicators. Frame decompression precedes the timing interval. No game images are included.

| View | Orbit ratio | Sharpshooter mean px | XFeat mean px | ALIKE-T mean px |
| --- | ---: | ---: | ---: | ---: |
| A | 0.78 | 0.84 | 1.92 | 1.53 |
| B | 0.93 | 0.74 | 2.06 | 1.42 |

XFeat lost the A upward endpoint, leaving seven valid observations for its A mean. All other cells have eight. These are tracker errors during replay. Live tap landing and the effect of zoom remain unmeasured in this series. Run `python camera_lab/view_report.py` from the repository root to reproduce the summaries.
