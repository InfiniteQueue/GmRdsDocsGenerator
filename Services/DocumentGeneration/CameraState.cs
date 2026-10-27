using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary> Where the graphic viewer's camera is, which way it faces and how far it's zoomed, so it can be put back later </summary>
    internal sealed class CameraState
    {
        readonly TxCamera camera;
        readonly double distance;

        CameraState(TxCamera camera, double distance)
        {
            this.camera = camera;
            this.distance = distance;
        }

        public static CameraState Read(TxGraphicViewer viewer)
        {
            var current = viewer.CurrentCamera;
            return new CameraState(new TxCamera(current.ReferencePoint, current.Position, current.UpVector), viewer.CameraDistance);
        }

        public void Apply(TxGraphicViewer viewer)
        {
            //The distance is set after the camera, as setting the camera doesn't restore the zoom
            viewer.SetCamera(camera);
            viewer.CameraDistance = distance;
            TxApplication.RefreshDisplay();
        }
    }
}
