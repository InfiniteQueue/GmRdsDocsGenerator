using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static GmRdsDocsGenerator.Statics.SnapshotStatics;
using GmRdsDocsGenerator.Models;
using Tecnomatix.Engineering;
using System.Diagnostics;
using System.Drawing;
using GmRdsDocsGenerator.Services.DocumentGeneration;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal abstract class ViewSetupBase : IDisposable
    {
        protected ViewStateManager viewStateRegistry;
        protected ViewSetupBase() { }


        protected static void HideAll()
        {
            foreach(var item in TxApplication.ActiveDocument.PhysicalRoot.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>()
                .Concat(TxApplication.ActiveDocument.OperationRoot.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>()))
            {
                //Debug.WriteLine(item.Name);
                item.Blank();
            }
        }
        protected abstract void PerformSetup();
        protected abstract void Cleanup();
        public void Dispose()
        {
            Cleanup();
            viewStateRegistry?.DocumentViewSnapshot?.LoadDisplayData();
        }

        protected static void DisplayAll(IEnumerable<ITxObject> objects)
        {
            foreach (var dispObject in objects.OfType<ITxDisplayableObject>()) dispObject.Display();
            BlankAll(TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))));
        }
        protected static void BlankAll(IEnumerable<ITxObject> objects)
        {
            foreach (var dispObject in objects.OfType<ITxDisplayableObject>()) dispObject.Blank();
        }



        /// <summary> Applies this view to the document. Called by ViewStateManager.ActiveView after the previous view is disposed </summary>
        public void Setup()
        {
            PerformSetup();
        }

        //Generics are used here to allow the static function NewSetup to return a correctly typed instance of the overriding subclass
        /// <summary> Creates the view without applying it; call Setup, or assign it to ViewStateManager.ActiveView, to apply it </summary>
        public static T NewSetup<T>(ViewStateManager viewStateRegistry) where T : ViewSetupBase, new()
        {
            var newObject = new T();

            newObject.viewStateRegistry = viewStateRegistry;

            return newObject;
        }
        protected void RecolorCategory(CategoryRegistry.ObjCategories category)
        {
            viewStateRegistry.Categories.ApplyCategoryColor(category);
        }

        /// <summary>
        /// The EOAT to hide when only the one at eoatIndex in allEoat should be shown. Only objects categorised as EOAT are hidden,
        /// as GetEOAT can also return e.g. the robot side of a toolchanger
        /// </summary>
        protected IEnumerable<ITxObject> OtherEoat(IList<ITxDevice> allEoat, int? eoatIndex)
        {
            if (!(eoatIndex is int index)) return Enumerable.Empty<ITxObject>();
            var categorisedEoat = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.EOAT].ToList();
            return allEoat.Where((x, i) => i != index && categorisedEoat.Contains(x)).ToList();
        }

        /// <summary> Gap left between the displayed objects and the edges of the view, as a fraction of its height (top and bottom) or width (sides) </summary>
        const double ZoomMargin = 0.04;

        /// <summary>
        /// ZoomToFit frames the bounding sphere of the displayed objects, which leaves a border that depends on their shape and the view direction.
        /// This measures where the objects actually appear after zooming to fit, then centres them and zooms so the tightest border is ZoomMargin
        /// </summary>
        protected static void ZoomToFitWithMargin(TxGraphicViewer viewer)
        {
            viewer.ZoomToFit();
            if (!(ViewerCapture.MeasureContent() is RectangleF content)) return;

            //Pan so the content's centre moves to the centre of the view. How far a world step moves on screen is found by projecting it,
            //so this doesn't rely on the camera's handedness or projection
            var viewport = ViewerCapture.ViewportSize();
            var camera = viewer.CurrentCamera;
            var forward = camera.ReferencePoint - camera.Position;
            forward.Normalize();
            var up = camera.UpVector - forward * TxVector.DotProduct(camera.UpVector, forward);
            up.Normalize();
            var right = TxVector.CrossProduct(forward, up);

            var step = viewer.ViewRectangle.Height > 0 ? viewer.ViewRectangle.Height / 4 : 1000;
            var centre = viewer.PointScreenCoordinates(camera.ReferencePoint);
            var rightOnScreen = viewer.PointScreenCoordinates(camera.ReferencePoint + right * step) - centre;
            var upOnScreen = viewer.PointScreenCoordinates(camera.ReferencePoint + up * step) - centre;
            double dx = (content.X + content.Width / 2 - 0.5) * viewport.Width, dy = (content.Y + content.Height / 2 - 0.5) * viewport.Height;
            var determinant = rightOnScreen.X * upOnScreen.Y - rightOnScreen.Y * upOnScreen.X;
            if (Math.Abs(determinant) > 1e-9)
            {
                var alongRight = (dx * upOnScreen.Y - dy * upOnScreen.X) / determinant;
                var alongUp = (rightOnScreen.X * dy - rightOnScreen.Y * dx) / determinant;
                var offset = right * (alongRight * step) + up * (alongUp * step);
                viewer.CurrentCamera = new TxCamera(camera.ReferencePoint + offset, camera.Position + offset, camera.UpVector);
            }

            var zoom = (1 - 2 * ZoomMargin) / Math.Max(content.Width, content.Height);
            viewer.CameraDistance /= zoom;
            TxApplication.RefreshDisplay();
        }

        protected void HideCables()
        {
            foreach (var item in TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxCable))).OfType<TxCable>())
            {
                item.Blank();
            }
        }

        protected void FeatureLineShadedView()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.FLShadedView");
        }
    }

}
