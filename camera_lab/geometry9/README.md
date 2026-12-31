# Geometry 9 · independent stick timing

In the Geometry 8 session at estimated 41% zoom the controller carried its scale estimate through all nine steep taps. None used timed continuation and none had a verified arrival. The visual controller needed recent measured speed before committing to a hold. Those observations cannot establish which taps reached a camera boundary.

## Movement

[TimedPan](../../PSPen.Core/TimedPan.cs) projects the original pen coordinate onto the ground plane using the most recent available pitch or a default. Invert the per-axis square response, choose deflection from distance and the Live slider, and bound predicted screen speed. [SolResponse](../../PSPen.Core/SolResponse.cs) supplies the partial-stick response and speed surface for the four recorded limits. Estimated hold equals plane distance divided by projected speed, adjusted by the learned speed ratio and the seven equivalent milliseconds of net travel from the two command edges.

Each move queues a neutral contact, 40 ms dwell, deflection, timed neutral return and lift. The Shizuku worker counts from the deflection dispatch and can execute the queue with no video callbacks. A tap inside the 9 px tolerance skips the stick. Each nonzero hold is limited to 30–15,000 ms. At extreme perspective this ceiling can leave a distant tap short. A replacement tap expires the outstanding hold. The normal pause, focus, permission, map mode and disconnect checks still apply.

## Corrections and verification

- Live uses trustworthy along-track movement to adjust the existing neutral deadline after at least two measurements. The permitted interval is half to one and a half times the initial duration, within the hold limits. Weak or stationary matches leave the current deadline intact.
- A stable point track after release can authorize up to two smaller correction passes if it shows substantial progress with a residual of at most 180 px. A predicted endpoint, missing frames, or an orbit alone cannot authorize a queued button. An 850 ms verification timeout clears the queue. A timed finish is recorded separately from an aligned result.
- [TravelMemory](../../PSPen.Core/TravelMemory.cs) saves numeric speed ratios from verified pans on the tablet. It uses three pitch bands, eight directions and eleven zoom bins. Nearby zoom observations have more influence and other directions receive less weight. The older Geometry 6–8 forecast weights are separate. A fresh Geometry 9 installation starts with a neutral speed multiplier.
- Timed only uses the same schedule without Live sharing, visual corrections or automatic arrival. Standard periodic checks still identify the reticle, fleet and camera pitch. The model cannot detect a boundary or verify that the game accepted its input.

## Tablet comparison

Use the PSPen layout, PS5 Pro and Live 2.0×. Compare the same steep taps before and after a zoom and repeat with Timed only. Note visible misses and distinguish map edges. In PSPen logs compare Live plan, Stick requested, Live neutral, Live timed finish and Map arrived. Record the initial duration, revised duration, delivered duration, pass number and whether an arrival was verified. The Model overlay shows a prediction when the visual sample is weak.

The .NET tests include a complete contact sequence without video, 144 projected directions and views, fast and slow synthetic cameras, speed persistence, missing references, stale callbacks and selection safeguards. The model checks cover software behavior. Only gameplay can establish actual alignment on the console.
