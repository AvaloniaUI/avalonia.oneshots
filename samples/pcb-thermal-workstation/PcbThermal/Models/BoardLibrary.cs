using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using static PcbThermal.Models.ComponentKind;
using Pk = PcbThermal.Models.PackageStyle;

namespace PcbThermal.Models;

/// <summary>The three board designs. All geometry and thermal properties are generated here, locally.</summary>
public static class BoardLibrary
{
    public static IReadOnlyList<BoardDesign> CreateAll() => [BuildIot(), BuildMotor(), BuildCompute()];

    // ------------------------------------------------------------------------------------------
    //  1. Compact IoT sensor node: 50 x 36 mm, two layers, battery powered
    // ------------------------------------------------------------------------------------------
    private static BoardDesign BuildIot()
    {
        var d = new BoardDesign
        {
            Id = "iot", Name = "SN-50 IoT Sensor Node", ShortName = "IoT sensor",
            Summary = "Battery-powered BLE sensor node with USB-C charging",
            Stackup = "2 layers · 1.0 mm FR-4 · 1 oz Cu · ENIG",
            Width = 50, Height = 36, CornerRadius = 2.5,
            Mask = Color.Parse("#15396A"), MaskCopper = Color.Parse("#1F5290"), MaskDeep = Color.Parse("#0E2A4E"),
            Substrate = Color.Parse("#B9AA78"), Pad = Color.Parse("#CFA94E"), PadHi = Color.Parse("#F3DE98"),
            CellSize = 1.25, SheetConductance = 0.016, AreaHeatCapacity = 0.0024, SilkSize = 0.82,
            DefaultA = new Conditions { Ambient = 25, Airflow = 0.2, Load = 1.0, Heatsink = 0 },
            DefaultB = new Conditions { Ambient = 35, Airflow = 0.2, Load = 1.5, Heatsink = 0 },
            ConditionBNote = "fast charge + continuous TX at 35 °C",
            ScaleMin = 24, ScaleMax = 62,
            DefaultMonitors = ["U7", "U9", "U1", "L1"],
        };
        d.Keepouts.Add(new Rect(1.0, 8.4, 7.6, 20.4));
        var b = new BoardBuilder(d, 11);
        foreach (var (x, y) in new[] { (3.2, 3.2), (46.8, 3.2), (3.2, 32.8), (46.8, 32.8) }) b.Hole(x, y, 2.2, 4.2);

        // Printed meander antenna with a shorting leg.
        var ant = new List<Point> { new(8.8, 15), new(2.0, 15) };
        bool left = true;
        for (double y = 16.6; y < 27.9; y += 1.6)
        {
            ant.Add(new Point(left ? 2.0 : 7.2, y));
            left = !left;
            ant.Add(new Point(left ? 2.0 : 7.2, y));
        }
        d.AntennaTraces.Add(ant.ToArray());
        d.AntennaTraces.Add([new Point(7.2, 15), new Point(7.2, 9.6), new Point(3.6, 9.6)]);

        var u1 = b.Part("U1", IntegratedCircuit, Pk.Qfn, "QFN-48", "NX5284\nBLE SoC", "Bluetooth LE SoC, Cortex-M4F", 17, 15, 7, 7, 48, 0.17, 14, tmax: 105);
        u1.Burst = true; u1.Period = 22; u1.Ripple = 0.5; u1.IdleFraction = 0.35; u1.HeatsinkCapable = true;
        b.Part("Y1", Crystal, Pk.Crystal, "2016", "32.0", "32 MHz crystal", 11.6, 10.4, 2.0, 1.6, 4, 0.001, 150, tmax: 85);
        b.Part("Y2", Crystal, Pk.Crystal, "3215", "32K", "32.768 kHz crystal", 11.4, 20.8, 3.2, 1.5, 2, 0.0005, 150, rot: 90, tmax: 85);
        var u2 = b.Part("U2", IntegratedCircuit, Pk.Soic, "SOIC-8", "W25Q64\n64 MBIT", "64 Mbit SPI NOR flash", 27.6, 10.6, 5.9, 4.9, 8, 0.03, 45, tmax: 85);
        var u3 = b.Part("U3", Sensor, Pk.SensorLga, "LGA-14", "IMU", "6-axis inertial sensor", 16.4, 25.6, 2.5, 3.0, 14, 0.006, 90, tmax: 85);
        var u4 = b.Part("U4", Sensor, Pk.SensorLga, "DFN-8", "RH", "Humidity and temperature sensor", 22.6, 28.4, 2.5, 2.5, 8, 0.003, 90, tmax: 85);
        var u5 = b.Part("U5", Sensor, Pk.SensorLga, "LGA-8", "BAR", "Barometric pressure sensor", 28.0, 28.4, 2.0, 2.0, 8, 0.002, 100, tmax: 85);
        var u6 = b.Part("U6", Sensor, Pk.SensorLga, "DFN-6", "ALS", "Ambient light sensor", 11.8, 28.6, 2.0, 2.0, 6, 0.002, 100, tmax: 85);
        var u7 = b.Part("U7", Regulator, Pk.Qfn, "DFN-10", "CHG\n4056", "Li-ion charger, 500 mA", 37.2, 11.8, 3, 3, 12, 0.40, 26);
        u7.HeatsinkCapable = true; u7.Ripple = 0.1; u7.Period = 60;
        var u8 = b.Part("U8", Regulator, Pk.Sot23, "SOT-563", "BK33", "3.3 V buck converter", 35.6, 22.6, 2.7, 2.9, 6, 0.14, 55);
        b.Part("L1", Inductor, Pk.PowerInductor, "4020", "4R7", "4.7 µH power inductor", 38.6, 27.6, 4, 4, 2, 0.07, 30, height: 2);
        var u9 = b.Part("U9", Regulator, Pk.Sot23, "SOT-23-5", "LDO18", "1.8 V LDO regulator", 31.6, 17.2, 2.7, 2.9, 5, 0.21, 60);
        u9.HeatsinkCapable = true;
        b.Part("U10", IntegratedCircuit, Pk.Sot23, "SOT-23-6", "ESD", "USB ESD protection array", 39.6, 16.6, 2.7, 2.9, 6, 0.004, 80, rot: 90);
        b.Part("J1", Connector, Pk.UsbC, "USB-C 16P", "", "USB Type-C receptacle", 46.2, 18, 8.94, 7.3, 16, 0.02, 40, rot: 270, tmax: 85, height: 3.2);
        b.Part("J2", Connector, Pk.WireToBoard, "JST-PH 2P", "", "Battery connector", 38.0, 4.1, 6.0, 4.6, 2, 0.01, 60, tmax: 85, height: 4.5);
        b.Part("J3", Connector, Pk.Header, "2x5 1.27 mm", "", "SWD debug header", 24.6, 3.6, 6.85, 3.04, 10, 0, 80, tmax: 105, height: 2.5);
        b.Part("J4", Connector, Pk.Header, "1x8 2.54 mm", "", "Expansion header", 25.4, 33.2, 20.8, 2.6, 8, 0, 80, tmax: 105, height: 8);
        b.Part("SW1", Switch, Pk.TactSwitch, "SMD 4x3", "", "Reset switch", 41.6, 31.6, 4.6, 3.2, 4, 0, 100, tmax: 85, height: 2);
        b.Part("D1", Diode, Pk.Diode, "SOD-123", "", "Schottky diode", 32.4, 7.4, 2.7, 1.5, 2, 0.09, 70);
        b.Part("C1", Capacitor, Pk.Tantalum, "Case B", "47", "47 µF tantalum capacitor", 33.0, 27.8, 3.5, 2.8, 2, 0.008, 60, tmax: 105, height: 1.9);
        for (int i = 0; i < 3; i++)
        {
            b.Part($"D{2 + i}", Diode, Pk.Led, "0603", "", "Status LED", 12.8 + 2.4 * i, 4.2, 1.6, 0.8, 2, 0.012, 130, rot: 90, tmax: 85);
            b.Res(12.8 + 2.4 * i, 6.6, "0402", 90, "330R", 0.012, force: true);
        }
        b.Cap(11.6, 14.1, "0402", 0, "1.2 pF", force: true);
        b.Cap(11.6, 15.9, "0402", 0, "0.8 pF", force: true);
        b.Chip(Inductor, "0603", 40.6, 21.3, 0, "600R", 0.01, force: true);

        b.Silk("SN-50", 27, 21.0, 1.7, bold: true);
        b.Silk("SENSOR NODE  REV C", 27, 22.9, 0.8);
        b.Silk("ANT", 5.6, 6.6, 0.8);
        b.Silk("BAT", 33.2, 3.4, 0.8);
        string[] pinNames = ["GND", "3V3", "SDA", "SCL", "A0", "A1", "TX", "RX"];
        for (int i = 0; i < 8; i++) b.Silk(pinNames[i], 25.4 + (i - 3.5) * 2.54, 31.1, 0.62);

        b.Decouple(u1, 8);
        b.Decouple(u2, 2);
        b.Decouple(u7, 3, "0603");
        b.Decouple(u8, 2, "0603");
        b.Decouple(u9, 2, "0603");
        b.Decouple(u3, 1); b.Decouple(u4, 1); b.Decouple(u5, 1); b.Decouple(u6, 1);
        b.Fill(new Rect(21.8, 13.8, 8.0, 3.4), 7);
        b.Fill(new Rect(19.4, 24.2, 11.6, 2.4), 8);
        b.Fill(new Rect(31.4, 10.0, 3.4, 5.2), 4, 0.5, "0402", true);

        b.Fanout(u1, 1.2, 2);
        b.Fanout(u2, 1.0, 2);
        b.Route(13.5, 15, 8.8, 15, 0.38);
        b.Bus(20.5, 13.2, 24.65, 10.6, 4, 0.42);
        b.Bus(18.0, 11.5, 24.6, 5.2, 3, 0.45, 0.15, 0.3);
        b.Bus(17.0, 18.5, 16.4, 24.0, 2, 0.45);
        b.Bus(19.4, 18.5, 22.6, 27.1, 2, 0.45, 0.15, 0.7);
        b.Bus(23.9, 28.4, 27.0, 28.4, 2, 0.4);
        for (int i = 0; i < 4; i++) b.Route(14.6 + i * 1.3, 18.5, 25.4 + (i - 3.5) * 2.54, 31.9, 0.15, 0.82);
        for (int i = 4; i < 8; i++) b.Route(25.4 + (i - 3.5) * 2.54, 31.9, 25.4 + (i - 3.5) * 2.54 - 1.2, 30.0, 0.15);
        b.Route(42.5, 16.5, 38.7, 12.4, 0.5);
        b.Route(37.2, 10.3, 38.0, 6.4, 0.5);
        b.Route(35.7, 12.2, 33.8, 8.0, 0.4);
        b.Route(36.4, 13.3, 35.6, 21.1, 0.45);
        b.Route(36.6, 24.0, 38.6, 25.6, 0.5);
        b.Route(36.6, 27.6, 34.8, 27.8, 0.5);
        b.Route(33.0, 26.4, 31.6, 18.7, 0.4);
        b.Route(30.2, 17.2, 20.5, 16.4, 0.3);
        for (int i = 0; i < 3; i++) b.Route(12.8 + 2.4 * i, 7.1, 14.6 + i * 1.1, 11.5, 0.15, 0.6);
        b.Stitch(new Rect(1.3, 1.3, 47.4, 33.4), 2.0, 0.55);
        b.Route(10, 24, 40, 9, 0.2, 0.5, true);
        b.Route(12, 31, 34, 20, 0.2, 0.3, true);
        b.Bus(20, 8, 44, 26, 3, 0.5, 0.18, 0.4, true);
        // Calibration: a sub-watt node; a small two-layer board has little copper to spread heat.
        foreach (var c in b.D.Components) c.Power = Math.Round(c.Power * 0.62, 3);
        return b.Finish();
    }

    // ------------------------------------------------------------------------------------------
    //  2. High-power BLDC motor controller: 100 x 80 mm, four layers, 2 oz copper
    // ------------------------------------------------------------------------------------------
    private static BoardDesign BuildMotor()
    {
        var d = new BoardDesign
        {
            Id = "motor", Name = "MC-48 BLDC Motor Controller", ShortName = "Motor controller",
            Summary = "Three-phase 48 V, 20 A inverter with shunt current sensing",
            Stackup = "4 layers · 1.6 mm FR-4 · 2 oz Cu · HASL",
            Width = 100, Height = 80, CornerRadius = 3,
            Mask = Color.Parse("#1D5A39"), MaskCopper = Color.Parse("#2B7A4F"), MaskDeep = Color.Parse("#14422A"),
            Substrate = Color.Parse("#C4B783"), Pad = Color.Parse("#BFC5CB"), PadHi = Color.Parse("#F0F3F5"),
            CellSize = 2.0, SheetConductance = 0.045, AreaHeatCapacity = 0.0036, SilkSize = 1.15,
            DefaultA = new Conditions { Ambient = 25, Airflow = 1.0, Load = 0.8, Heatsink = 0 },
            DefaultB = new Conditions { Ambient = 25, Airflow = 3.0, Load = 0.8, Heatsink = 3 },
            ConditionBNote = "3 m/s airflow with fan-cooled heatsinks",
            ScaleMin = 30, ScaleMax = 95,
            DefaultMonitors = ["Q1", "Q2", "R1", "U8"],
        };
        var b = new BoardBuilder(d, 23);
        foreach (var (x, y) in new[] { (4.5, 4.5), (95.5, 4.5), (4.5, 75.5), (95.5, 75.5) }) b.Hole(x, y, 3.2, 6.0);

        b.Pour(26, 16.6, 54, 3.6);
        b.Pour(24, 55.6, 58, 3.0);

        b.Part("J1", Connector, Pk.TerminalBlock, "2P 7.62 mm", "", "DC bus input, 24-48 V", 17, 8.2, 15.6, 10.2, 2, 0.12, 12, tmax: 105, height: 14);
        for (int i = 0; i < 4; i++)
        {
            var c = b.Part($"C{1 + i}", Capacitor, Pk.Electrolytic, "Radial 10x12", "470\n63V", "470 µF, 63 V bulk capacitor",
                33 + i * 11.5, 9.6, 10.3, 10.3, 2, 0.16, 12, tmax: 105, height: 12.5);
            c.Ripple = 0.1; c.IdleFraction = 0.1;
        }
        b.Part("D1", Diode, Pk.Diode, "SMC", "", "TVS diode, 58 V", 80.5, 9.2, 7.9, 5.9, 2, 0.04, 18, tmax: 150, height: 2.3);

        double[] xs = [30, 52, 74];
        string[] phase = ["A", "B", "C"];
        for (int i = 0; i < 3; i++)
        {
            double x = xs[i];
            b.Pour(x - 3.6, 32.3, 7.2, 4.0);
            var hs = b.Part($"Q{1 + i * 2}", Transistor, Pk.Dpak, "TO-252", "60N06\nMOSFET", $"Phase {phase[i]} high-side MOSFET, 60 V",
                x, 27, 9.9, 6.6, 3, 2.4, 3.0, rot: 90, tmax: 150, height: 2.3);
            var ls = b.Part($"Q{2 + i * 2}", Transistor, Pk.Dpak, "TO-252", "60N06\nMOSFET", $"Phase {phase[i]} low-side MOSFET, 60 V",
                x, 41.5, 9.9, 6.6, 3, 2.4, 3.0, rot: 90, tmax: 150, height: 2.3);
            hs.HeatsinkCapable = ls.HeatsinkCapable = true;
            hs.Ripple = ls.Ripple = 0.38; hs.Period = ls.Period = 46; hs.IdleFraction = ls.IdleFraction = 0.06;
            hs.Phase = i * 2.094; ls.Phase = i * 2.094 + Math.PI;
            var sh = b.Part($"R{1 + i}", Resistor, Pk.ChipResistor, "2512", "R005", $"Phase {phase[i]} shunt, 5 mΩ", x, 52.2, 6.3, 3.2, 2, 0.7, 20, tmax: 155, height: 0.7);
            sh.IdleFraction = 0.04; sh.Ripple = 0.3; sh.Period = 46; sh.Phase = i * 2.094 + Math.PI;
        }
        var drivers = new List<PcbComponent>();
        for (int i = 0; i < 3; i++)
        {
            double x = xs[i];
            var g = b.Part($"U{2 + i}", IntegratedCircuit, Pk.Soic, "SOIC-8", "HB2104\nDRIVER", $"Phase {phase[i]} half-bridge gate driver", x - 11, 34, 5.9, 4.9, 8, 0.3, 34);
            g.IdleFraction = 0.2;
            drivers.Add(g);
            b.Part($"D{2 + i}", Diode, Pk.Diode, "SOD-123", "", "Bootstrap diode", x - 11, 28.6, 2.7, 1.5, 2, 0.03, 70);
            b.Part($"U{5 + i}", IntegratedCircuit, Pk.Sot23, "SOT-23-5", "CSA", $"Phase {phase[i]} current-sense amplifier", x + 7.4, 52.2, 2.7, 2.9, 5, 0.03, 70);
        }
        var u1 = b.Part("U1", IntegratedCircuit, Pk.Qfp, "LQFP-48", "G431CB\nMOTOR MCU", "Motor-control MCU, Cortex-M4", 21, 63.5, 9, 9, 48, 0.24, 22, tmax: 105, height: 1.4);
        b.Part("Y1", Crystal, Pk.Crystal, "3225", "8.000", "8 MHz crystal", 11.2, 60, 3.2, 2.5, 4, 0.001, 120, tmax: 85);
        var u8 = b.Part("U8", Regulator, Pk.Soic, "SOIC-8 EP", "LM5164\nBUCK", "48 V to 5 V buck regulator", 88, 25, 5.9, 4.9, 8, 0.5, 26);
        b.Part("D5", Diode, Pk.Diode, "SMA", "", "Catch diode", 88, 18.2, 5.2, 2.8, 2, 0.28, 30, tmax: 150, height: 2.2);
        b.Part("L1", Inductor, Pk.PowerInductor, "6045", "330", "33 µH power inductor", 88, 34, 6, 6, 2, 0.22, 20, height: 4.5);
        b.Part("C5", Capacitor, Pk.Electrolytic, "Radial 6.3x7", "100\n16V", "100 µF output capacitor", 88, 43.5, 6.6, 6.6, 2, 0.04, 25, tmax: 105, height: 7.5);
        var u9 = b.Part("U9", Regulator, Pk.Sot223, "SOT-223", "1117\n3V3", "3.3 V LDO regulator", 88, 54, 7.0, 6.5, 4, 0.45, 16);
        u9.HeatsinkCapable = true;
        b.Part("C6", Capacitor, Pk.Tantalum, "Case B", "22", "22 µF tantalum capacitor", 88, 61.6, 3.5, 2.8, 2, 0.006, 60, tmax: 105, height: 1.9);
        var u10 = b.Part("U10", IntegratedCircuit, Pk.Soic, "SOIC-8", "TCAN33\nCAN FD", "CAN FD transceiver", 33.5, 62, 5.9, 4.9, 8, 0.11, 45);
        b.Part("J2", Connector, Pk.TerminalBlock, "3P 7.62 mm", "", "Motor phase output", 52, 71.2, 23.3, 10.2, 3, 0.2, 10, rot: 180, tmax: 105, height: 14);
        b.Part("J3", Connector, Pk.WireToBoard, "JST-XH 5P", "", "Hall sensor connector", 76, 74.4, 12.5, 4.6, 5, 0, 60, rot: 180, tmax: 85, height: 6);
        b.Part("J4", Connector, Pk.WireToBoard, "JST-XH 4P", "", "CAN bus connector", 31, 74.4, 10.0, 4.6, 4, 0, 60, rot: 180, tmax: 85, height: 6);
        b.Part("J5", Connector, Pk.Header, "2x5 1.27 mm", "", "SWD debug header", 13.5, 71.6, 6.85, 3.04, 10, 0, 80, tmax: 105, height: 2.5);
        for (int i = 0; i < 3; i++)
        {
            b.Part($"D{6 + i}", Diode, Pk.Led, "0603", "", i == 0 ? "Power LED" : i == 1 ? "Run LED" : "Fault LED", 66 + i * 3, 60.2, 1.6, 0.8, 2, 0.014, 130, rot: 90, tmax: 85);
            b.Res(66 + i * 3, 63.0, "0603", 90, "1k", 0.015, force: true);
        }
        for (int i = 0; i < 3; i++)
        {
            double x = xs[i];
            b.Res(x - 5.4, 27, "0603", 90, "10R", 0.05, force: true);
            b.Res(x - 5.4, 41.5, "0603", 90, "10R", 0.05, force: true);
            b.Cap(x - 11, 26.2, "0805", 0, "1 µF", force: true);
        }

        b.Silk("MC-48", 52, 61.6, 2.4, bold: true);
        b.Silk("BLDC DRIVE  REV B", 52, 64.0, 1.0);
        string[] ph = ["U", "V", "W"];
        for (int i = 0; i < 3; i++) b.Silk(ph[i], 52 + (i - 1) * 7.62, 65.4 - 0.0, 1.2, bold: true, align: 0);
        b.Silk("+", 13.2, 15.0, 1.8, bold: true);
        b.Silk("-", 20.8, 15.0, 1.8, bold: true);
        b.Silk("VIN 24-48V", 17, 17.2, 1.0);
        b.Silk("CAN", 31, 70.4, 0.9);
        b.Silk("HALL", 76, 70.4, 0.9);
        b.Silk("SWD", 13.5, 68.6, 0.9);
        b.Silk("5V", 94.2, 34, 1.0, 270);
        b.Silk("3V3", 94.2, 54, 1.0, 270);
        b.Silk("HIGH VOLTAGE", 52, 14.6 + 7.2, 0.9);

        b.Decouple(u1, 8, "0603");
        foreach (var g in drivers) b.Decouple(g, 3, "0603");
        b.Decouple(u8, 3, "0805");
        b.Decouple(u9, 2, "0805");
        b.Decouple(u10, 2, "0603");
        b.Fill(new Rect(8, 22.5, 6.5, 22), 14, 0.5, "0603", true);
        b.Fill(new Rect(27, 59.4, 3.4, 9), 6, 0.6, "0603", true);
        b.Fill(new Rect(38.2, 59.6, 3.2, 5.4), 4, 0.6, "0603", true);
        b.Fill(new Rect(81.5, 22, 3.0, 26), 9, 0.4, "0603", true);
        b.Fill(new Rect(8, 48.5, 14, 5.5), 10, 0.55, "0603");

        b.Fanout(u1, 1.4, 2, 0.2);
        b.Route(17, 13.4, 27, 18.4, 2.4, 0.2);
        for (int i = 0; i < 4; i++) b.Route(33 + i * 11.5, 14.8, 33 + i * 11.5, 17.0, 1.8);
        b.Route(76.5, 9.2, 72, 17, 1.2);
        for (int i = 0; i < 3; i++)
        {
            double x = xs[i];
            b.Route(x, 20.2, x, 22.4, 2.6);
            b.Route(x, 46.4, x, 50.6, 2.2);
            b.Route(x, 53.8, x, 55.6, 2.2);
            b.Route(x + 4.6, 34.3, 52 + (i - 1) * 7.62, 66.3, 1.8, 0.78);
            b.Route(x + 3.6, 34.3, x + 4.6, 34.3, 1.8);
            b.Route(x - 8.05, 32.6, x - 5.4, 28.3, 0.3);
            b.Route(x - 8.05, 35.4, x - 5.4, 40.2, 0.3);
            b.Route(x - 5.4, 25.7, x - 2.0, 23.2, 0.3);
            b.Route(x - 5.4, 42.8, x - 2.0, 37.4, 0.3);
            b.Bus(x + 3.2, 52.2, x + 6.05, 52.2, 2, 1.9, 0.2);
            b.Bus(21 - 2 + i * 2, 59.0, x - 13.95, 34.8, 2, 0.5, 0.2, 0.25 + i * 0.2);
            b.Route(x + 8.75, 52.9, x + 10.4, 57.0, 0.2);
            b.ViaField(new Rect(x + 4.6, 22.6, 2.4, 7.2), 1.2);
            b.ViaField(new Rect(x + 4.6, 38.2, 2.4, 6.0), 1.2);
        }
        b.Bus(25.5, 62.0, 30.55, 62.0, 2, 0.6, 0.2);
        b.Bus(16.5, 65.5, 13.5, 70.0, 4, 0.45, 0.18);
        b.Bus(33.5, 64.5, 31.0, 72.0, 2, 0.6, 0.25);
        b.Bus(70.0, 72.6, 25.5, 65.4, 3, 0.5, 0.2, 0.04);
        b.Route(12.8, 60.0, 16.5, 61.6, 0.2);
        b.Route(88, 19.6, 88, 22.5, 0.9);
        b.Route(80, 18.4, 85.4, 18.2, 1.0);
        b.Route(88, 27.5, 88, 31.0, 0.9);
        b.Route(88, 37.0, 88, 40.2, 0.9);
        b.Route(88, 46.8, 88, 50.7, 0.8);
        b.Route(88, 57.3, 88, 60.2, 0.7);
        b.Route(84.5, 54, 25.5, 60.6, 0.5, 0.9, true);
        b.Route(66, 64.2, 25.5, 67.0, 0.2, 0.2, true);
        b.Bus(10, 30, 60, 48, 4, 0.7, 0.25, 0.3, true);
        b.Stitch(new Rect(2.0, 11.5, 96, 57), 3.0, 0.7);
        b.Stitch(new Rect(11.5, 2.0, 77, 76), 3.0, 0.7);
        // Calibration: conduction losses per switch and housekeeping parts sized for a bare 2 oz board.
        foreach (var c in b.D.Components)
        {
            if (c.Kind == ComponentKind.Transistor && c.Ref.StartsWith('Q')) { c.Power = 1.5; c.ThetaJB = 5.0; }
            else if (c.Package.StartsWith("SOIC")) c.Power = Math.Round(c.Power * 0.55, 3);
            else if (c.Ref == "D5") c.Power = 0.18;
        }
        return b.Finish();
    }

    // ------------------------------------------------------------------------------------------
    //  3. Densely populated compute module: 82 x 50 mm, eight layers, card-edge
    // ------------------------------------------------------------------------------------------
    private static BoardDesign BuildCompute()
    {
        var d = new BoardDesign
        {
            Id = "compute", Name = "CM-8 Compute Module", ShortName = "Compute module",
            Summary = "Quad-core SoC module with LPDDR4, eMMC, Wi-Fi and Gigabit PHY",
            Stackup = "8 layers · 1.2 mm high-Tg FR-4 · HDI · ENIG",
            Width = 82, Height = 50, CornerRadius = 1.5,
            Mask = Color.Parse("#1B1E22"), MaskCopper = Color.Parse("#2A3037"), MaskDeep = Color.Parse("#111315"),
            Substrate = Color.Parse("#8C845F"), Pad = Color.Parse("#CFA94E"), PadHi = Color.Parse("#F3DE98"),
            EdgeFingers = new Rect(6, 46.2, 70, 3.5), FingerPitch = 0.7, KeyNotchX = 30.4,
            CellSize = 1.64, SheetConductance = 0.05, AreaHeatCapacity = 0.0030, SilkSize = 0.74,
            DefaultA = new Conditions { Ambient = 25, Airflow = 1.2, Load = 1.0, Heatsink = 0 },
            DefaultB = new Conditions { Ambient = 25, Airflow = 1.2, Load = 0.35, Heatsink = 0 },
            ConditionBNote = "idle workload, 35 % load",
            ScaleMin = 30, ScaleMax = 88,
            DefaultMonitors = ["U1", "U5", "U2", "U6"],
        };
        var b = new BoardBuilder(d, 37);
        b.Hole(3.5, 3.5, 2.7, 5.0);
        b.Hole(78.5, 3.5, 2.7, 5.0);
        b.Pour(8.6, 8.2, 13.0, 16.4, 0.5);
        b.Pour(24.4, 15.4, 17.2, 17.2, 0.5);

        var u1 = b.Part("U1", IntegratedCircuit, Pk.BgaLidded, "FCBGA-400", "CM8 QUAD\nA72 SoC", "Quad-core application processor", 33, 24, 15, 15, 400, 3.0, 4.5, tmax: 105, height: 1.8);
        u1.HeatsinkCapable = true; u1.Ripple = 0.22; u1.Period = 70; u1.IdleFraction = 0.18;
        var u2 = b.Part("U2", IntegratedCircuit, Pk.Bga, "FBGA-200", "LPDDR4\n2 GB", "LPDDR4 memory, 2 GB", 50.6, 14.6, 7.5, 10.5, 200, 0.42, 12, tmax: 95, height: 1.0);
        var u3 = b.Part("U3", IntegratedCircuit, Pk.Bga, "FBGA-200", "LPDDR4\n2 GB", "LPDDR4 memory, 2 GB", 50.6, 31.4, 7.5, 10.5, 200, 0.42, 12, tmax: 95, height: 1.0);
        u2.Ripple = u3.Ripple = 0.15; u2.Period = u3.Period = 70; u3.Phase = u2.Phase = u1.Phase;
        var u4 = b.Part("U4", IntegratedCircuit, Pk.Bga, "BGA-153", "eMMC 5.1\n32 GB", "eMMC storage, 32 GB", 64.2, 21.5, 11.5, 13, 153, 0.28, 14, tmax: 85, height: 1.0);
        var u5 = b.Part("U5", Regulator, Pk.Qfn, "QFN-56", "PM8150\nPMIC", "Power-management IC, 5 rails", 14.5, 13.5, 7, 7, 56, 0.95, 9, height: 0.9);
        u5.HeatsinkCapable = true; u5.Ripple = 0.15; u5.Period = 70; u5.Phase = u1.Phase;
        for (int i = 0; i < 4; i++)
        {
            var l = b.Part($"L{1 + i}", Inductor, Pk.PowerInductor, "3015", i < 2 ? "1R0" : "2R2", (i < 2 ? "1.0" : "2.2") + " µH power inductor",
                6.6, 9.8 + i * 3.8, 3, 3, 2, 0.12, 32, height: 1.5);
            l.Ripple = 0.15; l.Period = 70; l.Phase = u1.Phase;
            b.Cap(9.7, 9.8 + i * 3.8, "0805", 90, "22 µF", force: true);
        }
        var u6 = b.Part("U6", IntegratedCircuit, Pk.ShieldedModule, "LGA-44 module", "WL-8822\nWi-Fi 5 / BT", "Wi-Fi 5 and Bluetooth module", 69, 37.2, 12, 12, 44, 0.75, 10, tmax: 85, height: 2.0);
        u6.Burst = true; u6.Period = 34; u6.Ripple = 0.45; u6.IdleFraction = 0.3;
        b.Part("J3", Connector, Pk.CoaxRf, "U.FL", "", "Antenna connector", 78.3, 33, 2.6, 2.6, 3, 0, 120, tmax: 90, height: 1.2);
        var u7 = b.Part("U7", IntegratedCircuit, Pk.Qfn, "QFN-48", "RTL8211\nGbE PHY", "Gigabit Ethernet PHY", 13, 35.5, 6, 6, 48, 0.52, 13, height: 0.85);
        b.Part("Y2", Crystal, Pk.Crystal, "3225", "25.0", "25 MHz crystal", 6.2, 31, 3.2, 2.5, 4, 0.001, 120, tmax: 85);
        b.Part("Y1", Crystal, Pk.Crystal, "3225", "24.0", "24 MHz crystal", 24.5, 9.2, 3.2, 2.5, 4, 0.001, 120, tmax: 85);
        var u8 = b.Part("U8", IntegratedCircuit, Pk.Qfn, "QFN-36", "USB2514\nHUB", "USB 2.0 hub controller", 25.5, 40, 5, 5, 36, 0.28, 18, tmax: 85, height: 0.85);
        var u9 = b.Part("U9", IntegratedCircuit, Pk.Qfn, "WSON-8", "QSPI\n128M", "QSPI boot flash, 128 Mbit", 73.5, 9.5, 6, 5, 8, 0.05, 30, tmax: 85, height: 0.75);
        b.Part("U10", IntegratedCircuit, Pk.Sot23, "SOT-23-5", "EE", "ID EEPROM", 60.5, 9, 2.7, 2.9, 5, 0.002, 90, tmax: 85);
        var u11 = b.Part("U11", IntegratedCircuit, Pk.Soic, "TSSOP-14", "LVC8T", "8-bit level translator", 36, 40.2, 6.4, 5.0, 14, 0.035, 50, tmax: 85);
        var u12 = b.Part("U12", IntegratedCircuit, Pk.Soic, "TSSOP-14", "LVC8T", "8-bit level translator", 44.5, 40.2, 6.4, 5.0, 14, 0.035, 50, tmax: 85);
        b.Part("J2", Connector, Pk.Header, "1x4 1.27 mm", "", "Debug UART header", 40, 4.2, 5.6, 1.8, 4, 0, 90, tmax: 105, height: 2.0);
        for (int i = 0; i < 2; i++)
        {
            b.Part($"D{1 + i}", Diode, Pk.Led, "0603", "", i == 0 ? "Power LED" : "Activity LED", 61 + i * 2.6, 3.4, 1.6, 0.8, 2, 0.01, 130, tmax: 85);
            b.Res(66.6 + i * 1.8, 3.4, "0402", 90, "470R", 0.01, force: true);
        }

        b.Silk("CM-8 COMPUTE MODULE", 53, 44.7, 1.05, bold: true);
        b.Silk("REV 1.3", 9.5, 44.7, 0.75);
        b.Silk("1", 4.6, 47.4, 0.8);
        b.Silk("200", 78.2, 47.4, 0.8);

        b.Decouple(u1, 34, "0402", 0.5);
        b.Decouple(u2, 10); b.Decouple(u3, 10); b.Decouple(u4, 10);
        b.Decouple(u5, 12, "0402", 0.5);
        b.Decouple(u7, 10); b.Decouple(u8, 8); b.Decouple(u6, 6, "0603");
        b.Decouple(u9, 3); b.Decouple(u11, 2); b.Decouple(u12, 2);
        b.Fill(new Rect(41.8, 20.8, 16.2, 4.6), 30, 0.85);
        b.Fill(new Rect(19.4, 8.0, 3.6, 7.0), 8, 0.3);
        b.Fill(new Rect(27.6, 8.0, 10.5, 6.6), 26, 0.4);
        b.Fill(new Rect(56, 6.4, 3.2, 6.6), 6, 0.5, "0402", true);
        b.Fill(new Rect(63.4, 6.6, 6.0, 7.2), 14, 0.5);
        b.Fill(new Rect(4.6, 25.6, 6.0, 3.6), 8, 0.4);
        b.Fill(new Rect(18.4, 33.2, 4.6, 3.6), 8, 0.6);
        b.Fill(new Rect(29.6, 33.6, 14, 3.2), 22, 0.5);
        b.Fill(new Rect(52.6, 38.4, 9.0, 5.0), 20, 0.5);
        b.Fill(new Rect(4.8, 40.4, 14.5, 3.4), 16, 0.5);
        b.Fill(new Rect(76.6, 14, 3.4, 15), 14, 0.5, "0402", true);
        b.Fill(new Rect(43.2, 6.6, 3.0, 12), 8, 0.4, "0402", true);

        b.Fanout(u5, 1.1, 2); b.Fanout(u7, 1.1, 2); b.Fanout(u8, 1.0, 2); b.Fanout(u9, 1.0, 1);
        b.Fanout(u11, 0.9, 2); b.Fanout(u12, 0.9, 2);
        b.Bus(40.5, 20.4, 46.85, 15.2, 12, 0.3, 0.11);
        b.Bus(40.5, 28.2, 46.85, 31.0, 12, 0.3, 0.11);
        b.Bus(40.5, 24.0, 58.45, 22.4, 8, 0.32, 0.11, 0.7);
        b.Bus(37.5, 16.5, 70.5, 9.6, 6, 0.32, 0.11, 0.15);
        b.Bus(40.5, 30.4, 63.0, 36.4, 6, 0.32, 0.11, 0.55);
        b.Route(75.0, 34.0, 77.0, 33.0, 0.4);
        for (int i = 0; i < 3; i++) b.Route(18.0, 11.6 + i * 1.9, 25.5, 18.6 + i * 2.6, 0.8, 0.5);
        for (int i = 0; i < 4; i++) b.Route(8.1, 9.8 + i * 3.8, 11.0, 11.0 + i * 1.7, 0.55);
        b.Bus(25.5, 28.0, 16.0, 34.4, 6, 0.34, 0.12);
        b.Bus(13.0, 38.5, 13.0, 46.0, 10, 0.55, 0.14);
        b.Bus(30.0, 31.5, 26.5, 37.5, 4, 0.34, 0.12);
        b.Bus(25.5, 42.5, 23.6, 46.0, 6, 0.5, 0.14);
        b.Bus(35.0, 31.5, 36.0, 37.7, 6, 0.34, 0.12);
        b.Bus(38.4, 31.5, 44.5, 37.7, 6, 0.34, 0.12, 0.3);
        b.Bus(36.0, 42.7, 36.0, 46.0, 8, 0.6, 0.14);
        b.Bus(44.5, 42.7, 44.5, 46.0, 8, 0.6, 0.14);
        b.Bus(64.0, 43.2, 62.0, 46.0, 8, 0.6, 0.14);
        b.Bus(33.0, 16.5, 38.6, 5.2, 3, 0.4, 0.12, 0.25);
        b.Route(26.1, 9.2, 28.0, 16.5, 0.14);
        b.Route(7.8, 31.0, 10.0, 34.0, 0.14);
        for (double x = 7.4; x < 75; x += 2.1)
        {
            if (!b.PointFree(x, 45.1, 0.3)) continue;
            b.Trace(0.14, false, new Point(x, 46.2), new Point(x, 45.1));
            b.Via(x, 45.1, 0.5, 0.2);
        }
        b.Stitch(new Rect(1.3, 8, 79.4, 36), 2.2, 0.5);
        b.Stitch(new Rect(8, 1.3, 66, 3.0), 2.2, 0.5);
        b.Bus(8, 24, 60, 40, 5, 0.5, 0.16, 0.4, true);
        b.Bus(20, 6, 78, 28, 4, 0.5, 0.16, 0.6, true);
        // Calibration: an unsinked module in a ventilated enclosure, with the SoC as the dominant source.
        foreach (var c in b.D.Components)
        {
            if (c.Ref == "U1") { c.Power = 2.4; c.ThetaJB = 6.5; }
            else c.Power = Math.Round(c.Power * 0.5, 3);
        }
        return b.Finish();
    }
}
