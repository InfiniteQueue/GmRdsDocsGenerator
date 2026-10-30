using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using Tecnomatix.Engineering;
using Tecnomatix.Engineering.Ui;

namespace GmRdsDocsGenerator.Controls.DataEntryControls
{
    /// <summary>
    /// Process Simulate's frame box for a position: click in it and then click a frame in the graphic viewer to copy its position, or type one or open
    /// the frame editor from its button. The box is a WinForms control, made when this is loaded and released when it's unloaded so it stops listening to picks
    /// </summary>
    public class TxPositionBox : Border
    {
        public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(nameof(Position), typeof(TxTransformation), typeof(TxPositionBox),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((TxPositionBox)d).ShowPosition()));

        /// <summary> The position in the box, or null when it's empty </summary>
        public TxTransformation Position
        {
            get => (TxTransformation)GetValue(PositionProperty);
            set => SetValue(PositionProperty, value);
        }

        TxFrameEditBoxCtrl frameBox;
        /// <summary> Set while the box's own position is passed on, so it isn't put back into the box </summary>
        bool fromBox;

        public TxPositionBox()
        {
            Height = 24;
            Loaded += (s, e) => Create();
            Unloaded += (s, e) => Release();
        }

        void Create()
        {
            if (frameBox != null) return;
            //Settings as in the Relocator command's frame boxes
            frameBox = new TxFrameEditBoxCtrl()
            {
                EnableRelativeToWorkingFrameCoordinates = false,
                ListenToPick = true,
                PickLevel = TxPickLevel.Application,
                ValidatorType = TxValidatorType.Always,
            };
            ShowPosition();
            frameBox.ValidFrameSet += (s, e) => SetFromBox(e.Location);
            //Emptied by the user
            frameBox.InvalidFrameSet += (s, e) => { if (string.IsNullOrWhiteSpace(frameBox.Text)) SetFromBox(null); };
            //Stops listening to picks when focus moves elsewhere in this window, so only one box takes a pick.
            //Focus leaving for the graphic viewer deactivates the window, so the box keeps listening for that pick
            frameBox.LostFocus += (s, e) => { if (Window.GetWindow(this)?.IsActive == true) frameBox.LoseFocus(); };
            Child = new WindowsFormsHost { Child = frameBox };
        }

        void Release()
        {
            if (frameBox == null) return;
            var host = Child as WindowsFormsHost;
            Child = null;
            frameBox.UnInitialize();
            host?.Dispose();
            frameBox = null;
        }

        void SetFromBox(TxTransformation position)
        {
            fromBox = true;
            try { Position = position; }
            finally { fromBox = false; }
        }

        void ShowPosition()
        {
            if (frameBox == null || fromBox) return;
            if (Position == null) frameBox.Text = string.Empty;
            else frameBox.SetLocation(Position);
        }
    }
}
