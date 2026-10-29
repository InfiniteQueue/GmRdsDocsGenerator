using System;
using System.Collections.Generic;
using System.Linq;
using GmRdsDocsGenerator.Constants;
using GmRdsDocsGenerator.Models.DocumentPlan;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using Tecnomatix.Engineering.DataTypes.Graphics;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    /// <summary>
    /// Shows the tooling chosen for a robot user frame's slide, in the tooling's own colours, with the frame in orange.
    /// A robot's system frames are white, so they wouldn't show against the background. The frame is still hidden wherever it's inside the tooling
    /// </summary>
    internal abstract class ViewSetupUserFrameBase : ViewSetupBase
    {
        /// <summary> The slide's information: the frame, the tooling shown and the view direction chosen for it. Set by the slide </summary>
        public IUserFrameView Info { get; set; }

        /// <summary> Height of the close-up's view around the frame, in mm </summary>
        protected const double CloseUpViewHeight = 700;

        /// <summary> The frame shown in orange, given back its colour in Cleanup, or null if none has been recoloured </summary>
        TxFrame recoloredFrame;
        /// <summary> The recoloured frame's colour before it was shown in orange, or null if it had none assigned </summary>
        TxColor originalFrameColor;

        protected void ShowTooling()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            if (Info.ShownCollection is ITxObject collection)
            {
                DisplayAll(new[] { collection });
                viewStateRegistry.Categories.RestoreOriginalColorsAround(collection);
            }
            //Before the view direction is chosen and the camera zoomed, so frames inside the tooling aren't picked or framed
            HideUnwantedParts();
            FeatureLineShadedView();
        }

        protected override void ShowFrames()
        {
            var frame = Info.Frame;
            if (recoloredFrame != frame)
            {
                RestoreFrameColor();
                try { originalFrameColor = frame.Color; }
                catch (TxException) { originalFrameColor = null; } //Thrown by objects with no colour assigned
                recoloredFrame = frame;
            }
            frame.Color = GMColours.Orange;
            frame.Display();
        }

        void RestoreFrameColor()
        {
            if (recoloredFrame == null) return;
            if (originalFrameColor != null) recoloredFrame.Color = originalFrameColor;
            else recoloredFrame.RestoreColor();
            recoloredFrame = null;
            originalFrameColor = null;
        }

        protected TxVector FrameOrigin => Info.Frame.AbsoluteLocation.Translation;

        /// <summary> Looks along forward at the frame, with world Z upright and the view CloseUpViewHeight tall at the frame </summary>
        protected void SetCloseUpCamera(TxGraphicViewer viewer, TxVector forward)
        {
            var origin = FrameOrigin;
            viewer.SetCamera(new TxCamera(origin, origin - forward * 1000, UpFor(forward)));
            var height = viewer.ViewRectangle.Height;
            if (height > 0) viewer.CameraDistance *= CloseUpViewHeight / height;
        }

        /// <summary> World Z projected perpendicular to the view direction </summary>
        protected static TxVector UpFor(TxVector forward)
        {
            var worldUp = new TxVector(0, 0, 1);
            var up = worldUp - forward * TxVector.DotProduct(worldUp, forward);
            up.Normalize();
            return up;
        }

        #region Choosing the view direction

        /// <summary> Elevation of an isometric view, the angle above horizontal of the (1, 1, 1) diagonal </summary>
        static readonly double IsoElevation = Math.Atan(1 / Math.Sqrt(2)) * 180 / Math.PI;
        /// <summary> Share of the frame that has to be unobscured from one of the isometric views before views further from isometric are tried </summary>
        const double GoodVisibility = 0.9;
        /// <summary> Taken off a view's score per degree it is from isometric, so an isometric view wins unless another shows clearly more of the frame </summary>
        const double PenaltyPerDegree = 0.003;
        /// <summary> Taken off views from below, which are only used when they show far more of the frame </summary>
        const double FromBelowPenalty = 0.3;
        /// <summary> Points checked along each of the frame's drawn axes, besides its origin </summary>
        const int SamplesPerAxis = 8;
        /// <summary> How far in front of a point a surface has to be to hide it, in mm, so a frame on a surface isn't hidden by that surface </summary>
        const double HiddenTolerance = 5;
        /// <summary>
        /// Taken off a view's score per mm the hidden points are behind the surface in front of them, on average. A frame inside a part is hidden from
        /// every side, so this picks the side where it's nearest the surface
        /// </summary>
        const double PenaltyPerMmOfCover = 0.001;

        class ViewCandidate
        {
            public double Azimuth, Elevation, Penalty, Visible;
            /// <summary> How far, on average, the hidden points are behind the surface in front of them, in mm </summary>
            public double Cover;
            public double Score => Visible - Penalty - Cover * PenaltyPerMmOfCover;

            /// <summary> From the camera to the frame, for a camera at the azimuth (degrees anticlockwise from world +X) and elevation (degrees above the frame) </summary>
            public TxVector Forward
            {
                get
                {
                    double azimuth = Azimuth * Math.PI / 180, elevation = Elevation * Math.PI / 180;
                    return new TxVector(-Math.Cos(elevation) * Math.Cos(azimuth), -Math.Cos(elevation) * Math.Sin(azimuth), -Math.Sin(elevation));
                }
            }
        }

        static ViewCandidate Candidate(double azimuth, double elevation)
        {
            var isoElevation = elevation < 0 ? -IsoElevation : IsoElevation;
            var fromIso = Math.Abs(Math.IEEERemainder(azimuth - 45, 90)) + Math.Abs(elevation - isoElevation);
            return new ViewCandidate { Azimuth = azimuth, Elevation = elevation, Penalty = fromIso * PenaltyPerDegree + (elevation < 0 ? FromBelowPenalty : 0) };
        }

        /// <summary>
        /// Picks the roughly isometric view from which the tooling hides the least of the frame's drawn axes, and keeps it on Info for the overview.
        /// The eight isometric views are tried first, then, if none shows enough of the frame, views turned and tilted from the two best views from above
        /// </summary>
        protected TxVector ChooseViewDirection(TxGraphicViewer viewer)
        {
            var candidates = new List<ViewCandidate>();
            foreach (var azimuth in new[] { 45.0, 135, 225, 315 })
            {
                candidates.Add(Candidate(azimuth, IsoElevation));
                candidates.Add(Candidate(azimuth, -IsoElevation));
            }
            foreach (var candidate in candidates) MeasureVisibility(viewer, candidate);

            if (candidates.Max(x => x.Visible) < GoodVisibility)
            {
                var variants = candidates.Where(x => x.Elevation > 0).OrderByDescending(x => x.Score).Take(2)
                    .SelectMany(best => new[] { -25.0, 0, 25 }.SelectMany(turn => new[] { 20.0, IsoElevation, 55 }.Select(elevation => (best, turn, elevation))))
                    .Where(x => x.turn != 0 || x.elevation != IsoElevation)
                    .Select(x => Candidate(x.best.Azimuth + x.turn, x.elevation))
                    .ToList();
                foreach (var variant in variants) MeasureVisibility(viewer, variant);
                candidates.AddRange(variants);
            }

            var chosen = candidates.OrderByDescending(x => x.Score).First();
            Info.ViewDirection = chosen.Forward;
            Info.ViewDirectionText = $"Viewed from {Math.Round(chosen.Azimuth) % 360:0}° anticlockwise from world +X, {Math.Abs(chosen.Elevation):0}° {(chosen.Elevation < 0 ? "below" : "above")}. " +
                $"{chosen.Visible:P0} of the frame is unobscured" + (chosen.Visible < 1 ? $", the rest is about {chosen.Cover:0} mm behind the tooling in front of it" : string.Empty);
            return chosen.Forward;
        }

        /// <summary>
        /// Sets the share of the points along the frame's drawn axes that the tooling doesn't hide from the close-up camera looking along the candidate's direction,
        /// and how deep the hidden ones are. Each point is hidden when the surface picked at its pixel is nearer the camera than it is
        /// </summary>
        void MeasureVisibility(TxGraphicViewer viewer, ViewCandidate candidate)
        {
            SetCloseUpCamera(viewer, candidate.Forward);
            var camera = viewer.CurrentCamera.Position;
            var location = Info.Frame.AbsoluteLocation;
            var origin = location.Translation;
            var viewport = ViewerCapture.ViewportSize();
            var pickParameters = new TxGraphicsSingleObjectPickParameters();

            var points = new List<TxVector> { origin };
            foreach (var axis in new[] { new TxVector(1, 0, 0), new TxVector(0, 1, 0), new TxVector(0, 0, 1) })
            {
                var direction = location.RotateAndScale(axis);
                for (int i = 1; i <= SamplesPerAxis; i++) points.Add(origin + direction * (UserFrameInfo.AxisLength * i / SamplesPerAxis));
            }

            int visible = 0, hidden = 0;
            double cover = 0;
            foreach (var point in points)
            {
                var screen = viewer.PointScreenCoordinates(point);
                if (screen.X < 0 || screen.Y < 0 || screen.X >= viewport.Width || screen.Y >= viewport.Height) continue;
                var picked = viewer.PickSingleObject((int)Math.Round(screen.X), (int)Math.Round(screen.Y), pickParameters);
                var depth = PickedWorldPoint(picked) is TxVector surface ? Distance(camera, point) - Distance(camera, surface) : 0;
                if (depth <= HiddenTolerance) visible++;
                else
                {
                    hidden++;
                    cover += depth;
                }
            }
            candidate.Visible = (double)visible / points.Count;
            candidate.Cover = hidden == 0 ? 0 : cover / hidden;
        }

        /// <summary> Where the pick hit an object, or null when it hit nothing. The picked location is relative to the picked object, or the nearest locatable object containing it </summary>
        static TxVector PickedWorldPoint(TxGraphicsPickData picked)
        {
            if (picked == null || !picked.IsValid || picked.Object == null || picked.Location == null) return null;
            for (var obj = picked.Object; obj != null; obj = obj.Collection == obj ? null : obj.Collection)
            {
                if (obj is ITxLocatableObject locatable) return locatable.AbsoluteLocation.Transform(picked.Location.Translation);
            }
            return null;
        }

        static double Distance(TxVector a, TxVector b)
        {
            var d = a - b;
            return Math.Sqrt(TxVector.DotProduct(d, d));
        }

        #endregion

        protected override void Cleanup()
        {
            RestoreFrameColor();
            TxApplication.CommandsManager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }

    /// <summary> Close-up of a user frame's place on its tooling, from the roughly isometric view that hides the least of the frame </summary>
    internal class ViewSetupUserFrameCloseUp : ViewSetupUserFrameBase
    {
        protected override void PerformSetup()
        {
            ShowTooling();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            SetCloseUpCamera(viewer, ChooseViewDirection(viewer));
            TxApplication.RefreshDisplay();
        }
    }

    /// <summary>
    /// The whole of the tooling a user frame is on, looking the same way as the close-up so the frame is circled from the same side.
    /// Also the Hemmer UFrame slide's only screenshot, which has no close-up, so it chooses the direction itself
    /// </summary>
    internal class ViewSetupUserFrameOverview : ViewSetupUserFrameBase
    {
        protected override void PerformSetup()
        {
            ShowTooling();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            //The close-up is taken first, so its direction is normally already chosen
            var forward = Info.ViewDirection ?? ChooseViewDirection(viewer);
            var target = FrameOrigin;
            viewer.SetCamera(new TxCamera(target, target - forward * 5000, UpFor(forward)));
            ZoomToFitWithMargin(viewer);
        }
    }
}
