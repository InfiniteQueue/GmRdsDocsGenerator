using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Statics
{
    internal static class ViewerStatics
    {
        /// <summary>
        /// Points the viewer's camera, setting it twice. When the reference point moves far relative to the previous camera's distance, Process Simulate
        /// tilts the new camera's view direction, by up to tens of degrees for views looking straight down, e.g. moving to a robot 740 m from a view near the
        /// world origin. The second set starts from a camera already at the reference point, so it gets the requested direction
        /// </summary>
        public static void SetCamera(this TxGraphicViewer viewer, TxCamera camera)
        {
            viewer.CurrentCamera = camera;
            viewer.CurrentCamera = camera;
        }
    }
}
