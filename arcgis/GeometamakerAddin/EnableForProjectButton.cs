using ArcGIS.Desktop.Framework.Contracts;

namespace GeometamakerAddin
{
    /// <summary>
    /// Ribbon toggle button that turns automatic metadata generation on/off
    /// for the currently open project. The state is persisted per-project
    /// via Module1.OnWriteSettingsAsync, which the framework calls when the
    /// project is saved.
    /// </summary>
    internal class EnableForProjectButton : Button
    {
        protected override void OnUpdate()
        {
            IsChecked = Module1.Current.IsEnabledForProject;
        }

        protected override void OnClick()
        {
            Module1.Current.IsEnabledForProject = !Module1.Current.IsEnabledForProject;
            IsChecked = Module1.Current.IsEnabledForProject;
        }
    }
}
