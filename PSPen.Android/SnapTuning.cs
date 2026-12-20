using Android.Graphics;
using Android.Views;
using PSPen.Core;
using System.Numerics;

namespace PSPen.Droid;

public partial class PenService
{
    Controller? tuningStick;

    void EndTuning()
    {
        if (tuningStick == null) return;
        tuningStick.Release(true);
        tuningStick = null;
        output.Cancel();
    }

    enum SnapStep { Position, First, Second, Review }

    sealed class Landmarks(PenService service, Vector2 first, Vector2? second) : View(service)
    {
        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            int[] xy = new int[2];
            GetLocationOnScreen(xy);
            var origin = new Vector2(xy[0], xy[1]);
            var a = first - origin;
            using var paint = new Paint(PaintFlags.AntiAlias) { StrokeWidth = service.D(2) };
            paint.SetStyle(Paint.Style.Stroke!);
            paint.Color = Color.Rgb(255, 195, 86);
            int radius = service.D(12);
            canvas.DrawCircle(a.X, a.Y, radius, paint);
            if (second is not { } end) return;
            var b = end - origin;
            if (Vector2.Distance(a, b) > 2 * radius)
            {
                var inset = Vector2.Normalize(b - a) * radius;
                canvas.DrawLine(a.X + inset.X, a.Y + inset.Y, b.X - inset.X, b.Y - inset.Y, paint);
            }
            paint.Color = Color.Rgb(103, 229, 193);
            canvas.DrawCircle(b.X, b.Y, radius, paint);
        }
    }

    void TuneSnap(bool directional = false)
    {
        var profiles = Storage.LoadProfiles(this);
        var p = profiles.Active;
        var key = p.Bindings[Gesture.Hover];
        if (!Authorized || !map.Ready(key))
        {
            Toast.MakeText(this, !Authorized ? "Authorize Shizuku first." : $"Calibrate {key} first.", ToastLength.Long)!.Show();
            return;
        }
        Remove(ref bar);
        int length = SnapTravel.SuggestedTest(p);
        int round = 0;
        var accepted = new AimReading[2];
        string[] names = ["Horizontal", "Vertical", "Diagonal"];
        string[] motion = ["left", "up", "up and left"];
        int sentMs = 0;
        Vector2 start = default;

        void Finish()
        {
            EndTuning();
            Remove(ref calibrator);
            ShowBar();
        }

        void Save(SnapTravel sample, DirectionalAim? aim = null)
        {
            if (p.UsingMap) p.Rates.Record(p.Dial.Percent, sample, aim);
            else p.TravelFit = sample;
            Storage.SaveProfiles(this, profiles);
            var saved = Storage.LoadProfiles(this).Active;
            bool verified = aim == null || saved.Rates.Samples.Any(s => s.Stick == key && s.Speed == p.MapSpeed &&
                s.Zoom == p.Dial.Percent && s.Aim == aim);
            if (!verified || !saved.Tuned || (p.UsingMap ? saved.CalibrationRate != p.CalibrationRate : saved.TravelFit != sample))
            {
                Toast.MakeText(this, "Couldn't verify the measurement. Retry or cancel.", ToastLength.Long)!.Show();
                return;
            }
            Android.Util.Log.Info("PSPen", $"Snap saved at {p.MapSpeed}%, {p.SnapDuration(1)} ms to edge");
            if (aim != null) Android.Util.Log.Info("PSPen", $"Saved directional calibration {aim}");
            Toast.MakeText(this, $"{(aim == null ? "Speed" : "Aim and speed")} saved at zoom ≈{p.Dial.Percent}%, speed {p.MapSpeed}%. Press ▶ PSPen.", ToastLength.Short)!.Show();
            Finish();
        }

        void Guide(SnapStep step, Vector2? end = null)
        {
            Remove(ref calibrator);
            int duration = SnapTravel.TestDurations[length];
            int top = game.Top + D(42);
            int width = Math.Min(game.Width() - D(16), D(610));
            var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
            card.SetGravity(GravityFlags.CenterHorizontal);
            card.SetPadding(D(12), D(9), D(12), D(8));
            card.SetBackgroundColor(Color.Argb(245, 11, 25, 43));
            void Label(string message, int size, Color color)
            {
                var text = new TextView(this) { Text = message, TextSize = size, Gravity = GravityFlags.Center };
                text.SetTextColor(color);
                text.SetPadding(0, 0, 0, D(5));
                card.AddView(text, new LinearLayout.LayoutParams(-1, -2));
            }
            var actions = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            void Add(string name, System.Action action, bool primary = false)
            {
                var button = Tool(name, action);
                if (primary)
                {
                    button.SetBackgroundColor(Color.Rgb(103, 229, 193));
                    button.SetTextColor(Color.Rgb(11, 25, 43));
                }
                actions.AddView(button);
            }
            string title, detail;
            void Setup() => Guide(SnapStep.Position);
            void Next(AimReading reading)
            {
                accepted[round++] = reading;
                length = SnapTravel.SuggestedTest(p);
                Setup();
            }
            bool shorter = length > 0;
            bool longer = length + 1 < SnapTravel.TestDurations.Length;
            switch (step)
            {
                case SnapStep.Position:
                    title = $"Camera speed test   ·   Map {p.MapSpeed}%   ·   {duration} ms";
                    detail = "Use your finger on the virtual stick now. Find a distinct star near the center, away from map edges. Keep the same zoom.";
                    if (directional)
                    {
                        title = $"Map {p.MapSpeed}%   ·   {duration} ms";
                        detail = $"Use the virtual stick now to put a star {(round == 0 ? "near center" : "just below center")}. Keep zoom fixed. The star should move {motion[round]}.";
                    }
                    Add("Start test", () => Guide(SnapStep.First), true);
                    if (shorter) Add("Shorter", () => { length--; Setup(); });
                    if (longer) Add("Longer", () => { length++; Setup(); });
                    break;
                case SnapStep.First:
                    title = "1 of 2   ·   Tap the star once and lift";
                    detail = $"PSPen will pan for {duration} ms automatically. No dragging or pen button. Watch where the star goes.";
                    if (directional)
                    {
                        title = "Tap a star and lift";
                        detail = $"Watch that star move {motion[round]} during the automatic pan. No dragging or pen button.";
                    }
                    Add("Reposition", Setup);
                    break;
                case SnapStep.Second:
                    title = directional ? "Tap the same star again" : "2 of 2   ·   Tap the same star where it is now";
                    detail = "The amber ring marks its old position. Leave the map still and tap the star itself.";
                    if (longer) Add("No movement", () => { length++; Setup(); });
                    else Add("No movement", () => { Setup(); Toast.MakeText(this, "Check for menus and map edges. Cancel to increase Map speed.", ToastLength.Long)!.Show(); });
                    Add("Lost star", () => { if (shorter) length--; Setup(); });
                    break;
                default:
                    var point = end!.Value;
                    float pixels = Vector2.Distance(start, point);
                    var sample = SnapTravel.Measure(p, start, point, game.Width(), sentMs);
                    Android.Util.Log.Info("PSPen", $"Snap sample {pixels:F0} px over {sentMs} ms at {p.MapSpeed}%");
                    if (sample == null)
                    {
                        title = $"Star moved {pixels:F0} px   ·   Need {SnapTravel.MinimumPixels(game.Width())} px";
                        detail = longer ? "Try a longer pan. If the map stayed still, check the virtual stick and close any game menus."
                            : "Cancel and raise Map speed on the paused toolbar. Check the virtual stick and close any game menus.";
                        if (longer) Add("Try longer", () => { length++; Setup(); }, true);
                    }
                    else if (directional)
                    {
                        var reading = AimReading.Measure(p, round, start, point, game.Width(), sentMs);
                        if (reading is not { } valid)
                        {
                            title = "Check the direction";
                            detail = $"The star should move {motion[round]}. Retry away from map edges and mark the same star twice.";
                        }
                        else
                        {
                            Android.Util.Log.Info("PSPen", $"{names[round]} camera velocity {valid.Velocity.X:F1},{valid.Velocity.Y:F1} px/s");
                            title = $"{valid.Velocity.Length():F0} px/s";
                            detail = $"Star moved {pixels:F0} px in {sentMs} ms. Check that the rings mark the same star before and after the pan.";
                            if (round < 2)
                                Add($"Next · {names[round + 1]}", () => Next(valid), true);
                            else if (DirectionalAim.Fit(p, accepted[0], accepted[1], valid) is { } fit)
                            {
                                detail = $"Horizontal {accepted[0].Velocity.Length():F0}   ·   Vertical {accepted[1].Velocity.Length():F0}   ·   Diagonal {valid.Velocity.Length():F0} px/s\nSave all three to correct snap direction and hold time.";
                                Add("Save aim", () => Save(accepted[0].Travel, fit), true);
                            }
                            else
                            {
                                title = "Inconsistent directions";
                                detail = "Retry the diagonal or go back to check an earlier round. Keep zoom fixed and avoid map edges.";
                            }
                        }
                    }
                    else
                    {
                        title = $"{pixels * 1000 / sentMs:F0} px/s   ·   {pixels:F0} px in {sentMs} ms";
                        detail = $"Map {p.MapSpeed}%   ·   Zoom ≈{p.Dial.Percent}%\nSave only if both rings mark the same star before and after the pan.";
                        Add("Save speed", () => Save(sample), true);
                    }
                    Add("Retry", Setup);
                    break;
            }
            if (directional)
            {
                if (round > 0 && step is SnapStep.Position or SnapStep.Review)
                    Add("Back", () => { round--; length = SnapTravel.SuggestedTest(p); Setup(); });
                title = $"{round + 1}/3  {names[round]}   ·   {title}";
            }
            Android.Util.Log.Info("PSPen", $"Tune snap · {title}");
            Label(title, 18, Color.Rgb(103, 229, 193));
            Label(detail, 15, Color.White);
            Add("Cancel", Finish);
            var scroll = new HorizontalScrollView(this);
            scroll.AddView(actions);
            card.AddView(scroll);
            card.Clickable = true;

            // Only the card occupies the screen during setup. The game still
            // receives ordinary finger input outside it until Start test.
            if (step == SnapStep.Position)
            {
                calibrator = card;
                var lp = Layout(width, -2);
                lp.Y = top;
                wm.AddView(card, lp);
                return;
            }

            var panel = new FrameLayout(this) { Clickable = true };
            if (step is SnapStep.Second or SnapStep.Review)
                panel.AddView(new Landmarks(this, start, end), new FrameLayout.LayoutParams(-1, -1));
            panel.AddView(card, new FrameLayout.LayoutParams(width, -2, GravityFlags.Top | GravityFlags.CenterHorizontal)
                { TopMargin = top });
            bool tapping = false;
            Vector2 down = default;
            panel.Touch += (_, a) =>
            {
                a.Handled = true;
                if (step == SnapStep.Review || calibrator != panel || a.Event is not { } e) return;
                var location = new Vector2(e.RawX, e.RawY);
                if (e.ActionMasked == MotionEventActions.Down)
                {
                    down = location;
                    tapping = true;
                    return;
                }
                if (e.PointerCount > 1 || Vector2.Distance(down, location) > D(12) || e.ActionMasked == MotionEventActions.Cancel)
                    tapping = false;
                if (!tapping || e.ActionMasked != MotionEventActions.Up) return;
                tapping = false;
                if (!game.Contains((int)location.X, (int)location.Y)) return;
                if (!RemoteFocused() || !Authorized) { Close(); return; }
                if (step == SnapStep.Second) Guide(SnapStep.Review, location);
                else
                {
                    start = location;
                    Pan(duration);
                }
            };
            calibrator = panel;
            wm.AddView(panel, Layout(-1, -1));
        }

        void Pan(int duration)
        {
            // Only a narrow strip may intercept touches during the measurement.
            // The stick must land on Remote Play, never the calibration panel.
            Remove(ref calibrator);
            var strip = Tool("Panning…   Tap to cancel", Finish);
            var lp = Layout(-2, -2);
            lp.Y = game.Top + D(52);
            calibrator = strip;
            wm.AddView(strip, lp);
            ui.PostDelayed(() =>
            {
                if (calibrator != strip) return;
                if (!RemoteFocused() || !Authorized || map.WindowFrame != Frame) { Close(); return; }
                blockedOutput = false;
                tuningStick = new Controller(map, SendToGame);
                // Measure the raw slider position, independent of any previous
                // compensation. Recording a compensated input would bias the table.
                var test = p.Analog(AimReading.Direction(round) * 100, true, calibrating: true);
                var offset = map.Deflect(key, test) - map.Position(key);
                Android.Util.Log.Info("PSPen", $"Testing {key} {offset.Length():F2} px from neutral at {p.MapSpeed}% for {duration} ms");
                tuningStick.Pulse(key, test, duration, elapsed =>
                {
                    if (calibrator != strip) return;
                    sentMs = elapsed;
                    tuningStick = null;
                    ui.PostDelayed(() =>
                    {
                        if (calibrator == strip)
                            Guide(SnapStep.Second);
                    }, 650);
                });
            }, 180);
        }

        Guide(SnapStep.Position);
    }
}
