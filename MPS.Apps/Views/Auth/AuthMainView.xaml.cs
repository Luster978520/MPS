using Prism.Regions;
using System.Windows.Controls;
using MPS.Apps.ViewModels;

namespace MPS.Apps.Views
{
    /// <summary>
    /// AuthMainView.xaml 的交互逻辑
    /// </summary>
    public partial class AuthMainView : UserControl
    {
        private readonly IRegionManager _region;

        public AuthMainView(IRegionManager regionManager)
        {
            InitializeComponent();
            _region = regionManager;
            RegionManager.SetRegionManager(this, regionManager);
            RegionManager.UpdateRegions();

            Loaded += (s, e) =>
            {
                if (DataContext is AuthMainViewModel vm)
                {
                    vm.InitializeNavigation();
                }
            };

            Unloaded += (s, e) =>
            {
                var manager = RegionManager.GetRegionManager(this);
                if (manager != null)
                {
                    manager.Regions.Remove("UserRegion");
                }
            };
        }
    }
}