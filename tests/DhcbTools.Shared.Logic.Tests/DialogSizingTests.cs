using DhcbTools.Shared.Logic.Ui;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests
{
    public class DialogSizingTests
    {
        [Fact]
        public void Auto_scale_clamps_to_range()
        {
            Assert.Equal(DialogSizing.Scale(1706.7, 1018.7, 1010, 860), DialogSizing.Scale(1706.7, 1018.7, 1010, 860, 0, false));
            Assert.Equal(1.15, DialogSizing.Scale(2560, 1392, 1010, 860));
            Assert.Equal(0.72, DialogSizing.Scale(1280, 720, 1010, 860));
            Assert.Equal(1.0, DialogSizing.Scale(0, 0, 1010, 860));
            Assert.Equal(1.0, DialogSizing.Scale(1000, 1000, 0, 860));
        }

        [Fact]
        public void User_percent_is_honoured_but_fits_screen()
        {
            Assert.Equal(1.0, DialogSizing.Scale(1706.7, 1018.7, 1010, 860, 100));
            Assert.Equal(0.8, DialogSizing.Scale(1706.7, 1018.7, 1010, 860, 80));
            Assert.Equal(1.137, DialogSizing.Scale(1706.7, 1018.7, 1010, 860, 125));
            Assert.Equal(1.25, DialogSizing.Scale(2560, 1392, 1010, 860, 125));
            Assert.Equal(1.25, DialogSizing.Scale(0, 0, 1010, 860, 125));
            Assert.Equal(2.0, DialogSizing.Scale(0, 0, 1010, 860, 900));
            Assert.Equal(0.6, DialogSizing.Scale(300, 300, 1010, 860, 100));
        }

        [Fact]
        public void Large_window_does_not_exceed_design_size()
        {
            Assert.Equal(1.0, DialogSizing.Scale(2560, 1392, 1460, 940, 0, true));
            Assert.Equal(0.72, DialogSizing.Scale(1366, 728, 1460, 940, 0, true));
            Assert.Equal(1.0, DialogSizing.Scale(1706.7, 1018.7, 840, 700, 0, true));
        }

        [Theory]
        [InlineData(0.8, 1, 90)]
        [InlineData(1.137, 1, 125)]
        [InlineData(1.137, -1, 110)]
        [InlineData(0.8, -1, 80)]
        [InlineData(1.75, 1, 175)]
        [InlineData(1.0, -1, 90)]
        public void Step_moves_to_neighbouring_level(double current, int direction, int expected)
            => Assert.Equal(expected, DialogSizing.Step(current, direction));

        [Theory]
        [InlineData(0.813, 1, 100, 100)]
        [InlineData(0.743, 1, 100, 100)]
        [InlineData(1.137, 1, 150, 150)]
        [InlineData(1.137, -1, 150, 110)]
        [InlineData(0.853, 1, 0, 90)]
        [InlineData(1.0, 1, 100, 110)]
        [InlineData(1.0, -1, 100, 90)]
        [InlineData(0.6, -1, 60, 60)]
        [InlineData(2.0, 1, 200, 200)]
        public void Step_never_lowers_chosen_level(double current, int direction, int chosen, int expected)
            => Assert.Equal(expected, DialogSizing.Step(current, direction, chosen));

        [Fact]
        public void Labels_levels_and_centering()
        {
            Assert.Equal("Tự động", DialogSizing.Label(0));
            Assert.Equal("110 %", DialogSizing.Label(110));
            Assert.Equal(7, DialogSizing.Levels.Length);
            DialogSizing.Levels[0] = 1;
            Assert.Equal(80, DialogSizing.Levels[0]);
            Assert.Equal(250, DialogSizing.Center(100, 500, 200));
            Assert.Equal(100, DialogSizing.Center(100, 100, 200));
        }
    }
}
