using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace wim_updater.Views.UserControls
{
    /// <summary>
    /// Interaction logic for ButtonDesign.xaml
    /// </summary>
    public partial class ButtonDesign
    {
        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        // Using a DependencyProperty as the backing store for MyProperty.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(ButtonDesign), new PropertyMetadata(string.Empty));



        public int ButtonWidth
        {
            get => (int)GetValue(ButtonWidthProperty);
            set => SetValue(ButtonWidthProperty, value);
        }

        // Using a DependencyProperty as the backing store for ButtonWidth.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ButtonWidthProperty =
            DependencyProperty.Register(nameof(ButtonWidth), typeof(int), typeof(ButtonDesign), new PropertyMetadata(100));




        public Brush Color
        {
            get => (Brush)GetValue(ColorProperty);
            set => SetValue(ColorProperty, value);
        }

        // Using a DependencyProperty as the backing store for Color.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ColorProperty =
            DependencyProperty.Register(nameof(Color), typeof(Brush), typeof(ButtonDesign), new PropertyMetadata(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7289da"))));


        public ICommand Command
        {
            get => (ICommand)GetValue(CommandProperty);
            set => SetValue(CommandProperty, value);
        }
            
        public static readonly DependencyProperty CommandProperty = 
            DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(ButtonDesign), new PropertyMetadata(null));


        public ButtonDesign()
        {
            InitializeComponent();
        }
    }
}
