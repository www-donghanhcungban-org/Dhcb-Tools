using System;
using System.Collections.Generic;
using System.Linq;
using DhcbTools.Shared.Logic.Mep;
using Xunit;

namespace DhcbTools.Shared.Logic.Tests
{
    public class HangerRulesTests
    {
        [Theory]
        [InlineData("SupplyHydronic", HangerKind.PipeChilled)]
        [InlineData("ReturnHydronic", HangerKind.PipeChilled)]
        [InlineData("DomesticColdWater", HangerKind.PipeDomestic)]
        [InlineData("Recirculation", HangerKind.PipeDomestic)]
        [InlineData("Sanitary", HangerKind.PipeDrainage)]
        [InlineData("CondensateDrain", HangerKind.PipeDrainage)]
        [InlineData("Storm", HangerKind.PipeDrainage)]
        [InlineData("FireProtectWet", HangerKind.PipeFire)]
        [InlineData("FireProtectOther", HangerKind.PipeFire)]
        [InlineData("OtherPipe", HangerKind.PipeOther)]
        [InlineData("", HangerKind.PipeOther)]
        [InlineData(null, HangerKind.PipeOther)]
        public void FromClassification_MapsGroups(string? cls, HangerKind expected)
            => Assert.Equal(expected, HangerRules.FromClassification(cls));

        [Fact]
        public void PipeKinds_AreFive()
        {
            Assert.Equal(5, HangerRules.PipeKinds.Count);
            Assert.True(HangerRules.IsPipeKind(HangerKind.PipeFire));
            Assert.False(HangerRules.IsPipeKind(HangerKind.CableTray));
        }

        [Fact]
        public void Identify_StrongClassificationWins()
        {
            Assert.Equal(HangerKind.PipeChilled, HangerRules.Identify("SupplyHydronic", "FSP 1"));
        }

        [Fact]
        public void Identify_StrongButOtherFallsThroughToName()
        {
            // "Fitting" là yếu; "Foo" mạnh-không-biết → FromClassification trả PipeOther → dò tên
            Assert.Equal(HangerKind.PipeFire, HangerRules.Identify("Foo", "FSP 696"));
        }

        [Theory]
        [InlineData("CHWS 1", HangerKind.PipeChilled)]
        [InlineData("FSP 696", HangerKind.PipeFire)]
        [InlineData("SP-2", HangerKind.PipeDrainage)]
        [InlineData("CW 3", HangerKind.PipeDomestic)]
        [InlineData("Hệ chiller", HangerKind.PipeChilled)]
        [InlineData("Hệ chữa cháy", HangerKind.PipeFire)]
        [InlineData("Thoát nước thải", HangerKind.PipeDrainage)]
        [InlineData("Cấp nước sinh hoạt", HangerKind.PipeDomestic)]
        public void Identify_ByName_WhenClassificationWeak(string name, HangerKind expected)
            => Assert.Equal(expected, HangerRules.Identify("OtherPipe", name));

        [Fact]
        public void Identify_UnknownOrEmptyNames_ReturnsNull()
        {
            Assert.Null(HangerRules.Identify(null, "1234", "---", null, " "));
            Assert.Null(HangerRules.Identify("Global", "Mystery"));
            Assert.Null(HangerRules.Identify("Global", (string[])null!));
        }

        [Fact]
        public void DisplayName_CoversAllKinds()
        {
            foreach (HangerKind k in Enum.GetValues(typeof(HangerKind)))
            {
                Assert.False(string.IsNullOrEmpty(HangerRules.DisplayName(k)));
            }

            Assert.Equal("Nước lạnh / GN", HangerRules.DisplayName(HangerKind.PipeChilled));
            Assert.Equal("99", HangerRules.DisplayName((HangerKind)99));
        }

        [Theory]
        [InlineData(0.0, 5000, 1, HangerSlopeClass.Horizontal)]
        [InlineData(0.01, 5000, 2.5, HangerSlopeClass.Horizontal)]
        [InlineData(0.5, 800, 2.5, HangerSlopeClass.ShortInclined)]
        [InlineData(1.0, 3000, 2.5, HangerSlopeClass.LongInclined)]
        [InlineData(0.001, 100, -1, HangerSlopeClass.ShortInclined)]
        public void ClassifySlope_Cases(double sin, double len, double maxPct, HangerSlopeClass expected)
            => Assert.Equal(expected, HangerRules.ClassifySlope(sin, len, maxPct));

        [Fact]
        public void IsFlat_AndNeedsShim()
        {
            Assert.True(HangerRules.IsFlat(0.002));
            Assert.False(HangerRules.IsFlat(0.01));
            Assert.False(HangerRules.NeedsShim(5));
            Assert.True(HangerRules.NeedsShim(6));
        }

        [Theory]
        [InlineData("Union", true, false, HangerPassMode.PassThrough)]
        [InlineData("PipeFlange", true, false, HangerPassMode.PassThrough)]
        [InlineData("PipeMechanicalCoupling", true, false, HangerPassMode.PassThrough)]
        [InlineData("ChannelCableTrayUnion", true, false, HangerPassMode.PassThrough)]
        [InlineData("LadderCableTrayUnion", true, false, HangerPassMode.PassThrough)]
        [InlineData("Tee", true, false, HangerPassMode.PassMainRun)]
        [InlineData("Cross", true, false, HangerPassMode.PassMainRun)]
        [InlineData("Wye", true, false, HangerPassMode.PassMainRun)]
        [InlineData("LateralTee", true, false, HangerPassMode.PassMainRun)]
        [InlineData("LateralCross", true, false, HangerPassMode.PassMainRun)]
        [InlineData("ChannelCableTrayTee", true, false, HangerPassMode.PassMainRun)]
        [InlineData("ChannelCableTrayCross", true, false, HangerPassMode.PassMainRun)]
        [InlineData("LadderCableTrayTee", true, false, HangerPassMode.PassMainRun)]
        [InlineData("LadderCableTrayCross", true, false, HangerPassMode.PassMainRun)]
        [InlineData("Elbow", true, false, HangerPassMode.Stop)]
        [InlineData(null, true, false, HangerPassMode.Stop)]
        [InlineData("Tee", true, true, HangerPassMode.Stop)]
        [InlineData("Tee", false, false, HangerPassMode.Stop)]
        public void PassModeOf_Cases(string? part, bool fitting, bool valve, HangerPassMode expected)
            => Assert.Equal(expected, HangerRules.PassModeOf(part, fitting, valve));

        [Fact]
        public void Keys_AndJoinNames()
        {
            Assert.Equal("ONG|PipeFire", HangerRules.PipeGroupKey(HangerKind.PipeFire));
            Assert.Equal("MANG|Power", HangerRules.TrayGroupKey(" Power "));
            Assert.Equal("MANG|", HangerRules.TrayGroupKey(null));
            Assert.Equal("A / B", HangerRules.JoinSystemNames(new string?[] { "A", " ", null, "B", "A " }));
            Assert.Equal(string.Empty, HangerRules.JoinSystemNames(null));
        }

        [Fact]
        public void Exclusions()
        {
            var tap = HangerRules.TapExclusion(1000, 100, 50);
            Assert.Equal(900, tap.Key);
            Assert.Equal(1100, tap.Value);
            var def = HangerRules.TapExclusion(0, 0, -5);
            Assert.Equal(-150, def.Key);
            Assert.Equal(150, def.Value);
            var body = HangerRules.BodyExclusion(500, 300, 20);
            Assert.Equal(280, body.Key);
            Assert.Equal(520, body.Value);
            Assert.Equal(300, HangerRules.BodyExclusion(300, 500, -9).Key);
        }

        [Fact]
        public void RiserBrackets_Cases()
        {
            Assert.Empty(HangerRules.RiserBracketElevations(0, 5000, null, 0, 1000));
            Assert.Empty(HangerRules.RiserBracketElevations(5000, 5000, null, 4000, 1000));
            // 0..9500 mốc 5000, K=4000: mỗi khoảng chia đôi → 2500 và 7250
            var r = HangerRules.RiserBracketElevations(0, 9500, new[] { 5000.0, -1, 99999 }, 4000, 1000);
            Assert.Equal(new[] { 2500.0, 7250.0 }, r.ToArray());
            // không mốc, ngắn → không ê ke; dài vừa K → ép tối thiểu 1
            Assert.Empty(HangerRules.RiserBracketElevations(0, 900, null, 4500, 1000));
            Assert.Single(HangerRules.RiserBracketElevations(0, 3000, null, 4500, 1000));
            // có mốc, khoảng ngắn → không thêm
            Assert.Empty(HangerRules.RiserBracketElevations(0, 3000, new[] { 1500.0 }, 4500, 1000));
        }
    }

    public class HangerSpacingTableTests
    {
        private static readonly HangerSpacingTable Table = HangerSpacingTable.CreateDefault();

        [Fact]
        public void Ctor_NullThrows()
            => Assert.Throws<ArgumentNullException>(() => new HangerSpacingTable(null!));

        [Fact]
        public void Find_PicksRowByBoundary()
        {
            var r50 = Table.Find(HangerKind.PipeChilled, 50)!;
            Assert.Equal(3000, r50.MaxSpacingMm);
            Assert.Equal(10, r50.RodDiameterMm);
            Assert.Equal(3300, Table.Find(HangerKind.PipeChilled, 50.1)!.MaxSpacingMm);
            Assert.Equal(16, Table.Find(HangerKind.PipeOther, 250)!.RodDiameterMm);
            Assert.Equal(2100, Table.Find(HangerKind.PipeChilled, 0)!.MaxSpacingMm);
            Assert.Equal(1200, Table.Find(HangerKind.PipeDrainage, 200)!.MaxSpacingMm);
            Assert.Equal(1000, Table.Find(HangerKind.PipeDrainage, 100)!.MaxSpacingMm);
            Assert.Equal(1400, Table.Find(HangerKind.PipeDomestic, 63)!.MaxSpacingMm);
            Assert.Equal(4600, Table.Find(HangerKind.PipeFire, 150)!.MaxSpacingMm);
        }

        [Fact]
        public void Find_NoRowForKind_ReturnsNull()
        {
            Assert.Null(Table.Find(HangerKind.FloorFrame, 100));
            Assert.Null(new HangerSpacingTable(new HangerSpacingRow[0]).Find(HangerKind.PipeFire, 50));
        }

        [Fact]
        public void DefaultTable_CoversEveryKindExceptFloorFrame()
        {
            foreach (HangerKind k in Enum.GetValues(typeof(HangerKind)))
            {
                if (k == HangerKind.FloorFrame) continue;
                Assert.NotNull(Table.Find(k, 100));
                Assert.NotNull(Table.Find(k, 5000));
            }

            Assert.True(Table.Rows.Count > 40);
            Assert.Equal(2400, Table.Find(HangerKind.RoundDuct, 1000)!.MaxSpacingMm);
        }

        [Fact]
        public void FindBundle_UsesMinSpacingMaxRod()
        {
            // DN200 thép (4800, M16) + DN40 PPR cấp nước (1000, M8) + nhóm 80..150 (4800, M10)
            var row = Table.FindBundle(new[]
            {
                new KeyValuePair<HangerKind, double>(HangerKind.PipeChilled, 100),
                new KeyValuePair<HangerKind, double>(HangerKind.PipeDomestic, 40),
            })!;
            Assert.Equal(HangerKind.PipeBundle, row.Kind);
            Assert.Equal(1000, row.MaxSpacingMm);
            Assert.Equal(12, row.RodDiameterMm);
            Assert.Equal(80, row.FromMm);
            Assert.Equal(150, row.ToMm);
        }

        [Fact]
        public void FindBundle_NullCases()
        {
            Assert.Null(Table.FindBundle(null!));
            Assert.Null(Table.FindBundle(new KeyValuePair<HangerKind, double>[0]));
            // ống không có dòng riêng
            Assert.Null(Table.FindBundle(new[] { new KeyValuePair<HangerKind, double>(HangerKind.FloorFrame, 50) }));
            // bảng thiếu dòng nhóm chung
            var only = new HangerSpacingTable(new[] { new HangerSpacingRow(HangerKind.PipeFire, 0, 999, 3000, 10) });
            Assert.Null(only.FindBundle(new[] { new KeyValuePair<HangerKind, double>(HangerKind.PipeFire, 50) }));
        }
    }
}
