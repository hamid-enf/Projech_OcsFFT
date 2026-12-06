using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Enf.OcsFFT.App.Dialogs
{
    public sealed class PaletteItem
    {
        public string Title;
        public string Tag;
        public string ActionKey;
        public override string ToString() { return "[" + Tag + "] " + Title; }
    }

    public partial class CommandPaletteDialog : Window
    {
        private readonly List<PaletteItem> _allItems = new List<PaletteItem>();
        public string SelectedActionKey { get; private set; }

        public CommandPaletteDialog()
        {
            InitializeComponent();
            SeedCatalog();
            RefreshList("");
            Loaded += delegate { QueryBox.Focus(); };
        }

        private void SeedCatalog()
        {
            _allItems.Add(new PaletteItem { Tag = "DSP · Analog", Title = "DSP Analog Lab — circuits, active devices, control, HIL & mixed-signal", ActionKey = "dsp-analog" });
            _allItems.Add(new PaletteItem { Tag = "DSP · Digital", Title = "DSP Digital Lab — filters, FFT/STFT, audio DSP, spectral analysis & FPGA", ActionKey = "dsp-digital" });
            _allItems.Add(new PaletteItem { Tag = "DSP · Legacy", Title = "DSP Lab shortcut — routes legacy module links by topic", ActionKey = "dsp" });
            _allItems.Add(new PaletteItem { Tag = "DSP · K-12", Title = "11E. K-12 Resistor Breadboard, 74xx Logic, Electronics, WVD/EMD & Verilog RTL", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "DSP · B.Sc.", Title = "11A. Signals & Systems (Convolution, Fourier Gibbs, s/z Pole-Zero, LTI)", ActionKey = "dsp:11A" });
            _allItems.Add(new PaletteItem { Tag = "DSP · Control", Title = "11B. Modern Control (CARE LQR, SMC/MPC, SPICE, Monte Carlo, Vivado Tcl)", ActionKey = "dsp:11B" });
            _allItems.Add(new PaletteItem { Tag = "DSP · Ph.D.", Title = "11C. PhD DSP & Spatial Audio (OMP CS, Bispectrum, RIR, MVDR, AEC)", ActionKey = "dsp:11C" });
            _allItems.Add(new PaletteItem { Tag = "Online · IEEE 1876", Title = "11D. Unified Guided Lab, Auto-Grader, .ocslab HMAC, ABET + GUM & WebSocket Gateway", ActionKey = "dsp:11D" });
            _allItems.Add(new PaletteItem { Tag = "RF · Diploma..6G", Title = "RF & Microwave Lab (Smith, TDR, PA/Mixer, LNA, 5G NR, RIS/ISAC)", ActionKey = "rf" });
            _allItems.Add(new PaletteItem { Tag = "RF · Measurement", Title = "RF VNA Bench — board S11/S21, calibration & Touchstone", ActionKey = "rf-vna" });
            _allItems.Add(new PaletteItem { Tag = "RF · Diploma", Title = "Coax RG-58/LMR-400 Standing Wave |V(z)| & TDR Bounce", ActionKey = "rf:RG-58" });
            _allItems.Add(new PaletteItem { Tag = "RF · B.Sc.", Title = "NRZ/Manchester/AMI PSD + RRC ISI Eye & Circular Waveguide TE11/TM01", ActionKey = "rf:Waveguide" });
            _allItems.Add(new PaletteItem { Tag = "RF · M.Sc.", Title = "PA Load-Pull Contours, Colpitts Startup & MIMO Water-Filling", ActionKey = "rf:Load-Pull" });
            _allItems.Add(new PaletteItem { Tag = "RF · Ph.D.", Title = "3GPP TR 38.901 mmWave Hybrid OMP Beamforming & Dolph-Chebyshev Coupling", ActionKey = "rf:38.901" });
            _allItems.Add(new PaletteItem { Tag = "Warehouse · Lab", Title = "Parts Vault — Electronics Component Inventory, Resistor Bands & BOM Check", ActionKey = "parts" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · K-12..PhD", Title = "Robotics & Mechatronics Lab (6-DOF IK, BLDC-FOC, Stewart, ISO 15066)", ActionKey = "robotics" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · K-12", Title = "8-Sensor IR Line-Follower PID & S-Turn Track Arena", ActionKey = "robotics:Line-Follower" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · B.Sc.", Title = "Ackermann vs Mecanum Drive, Quaternion SLERP & H-Bridge 18A Stall", ActionKey = "robotics:H-Bridge" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · M.Sc.", Title = "Hybrid Position/Force Control (Raibert-Craig) & Industrial Sensors", ActionKey = "robotics:Hybrid" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · ISO", Title = "ISO/TS 15066 Effective Mass m_R & ISO 9283 Pose Repeatability", ActionKey = "robotics:9283" });
            _allItems.Add(new PaletteItem { Tag = "DSP · S2", Title = "Physical Breadboard + 4.5-Digit DMM, Arbitrary Pole-Zero Drag, 2D DCT, PR-QMF & GSP", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · S2", Title = "AM/FM Carson BW, Binomial/Chebyshev, 2-Port SOLT μ/μ', SAR LFM, OTFS & Pierce Osc", ActionKey = "rf:Carson" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · S2", Title = "Line Arena + Arduino .ino, 7-DOF DLS IK, AMCL SLAM, Quad SE(3) & ISO 13849-1", ActionKey = "robotics:AMCL" });
            _allItems.Add(new PaletteItem { Tag = "DSP · T2 IEEE", Title = "Free-Form MNA Solver, IEEE 519 Harmonics, Static-1 Hazard .vcd, Root Locus & MF10", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · T2 IEEE", Title = "IEEE 287 Smith Matching Builder, IEEE 802.11 BER/EVM, ITU-T G.652 Fiber & IEEE 686 CFAR", ActionKey = "rf:IEEE 287" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · T2", Title = "Live Animated Line Arena, IEEE RAS SLAM Costmap, IEC 61158 HART & ISO 9283/13849", ActionKey = "robotics:Costmap" });
            _allItems.Add(new PaletteItem { Tag = "DSP · U1/U2", Title = "Disk .ocsproj/.edf/.csv, Buck/Boost CCM/DCM, 2D-FFT Moire, Backlash N(X) & IEEE 1241 ADC LUT", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · U1/U2", Title = "Disk .s2p/.cf32/.dxf/.kicad_mod, Superhet IMD3, Text 16-QAM Hamming & 2D Ambiguity OS-CFAR", ActionKey = "rf:Superhet" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · U1/U2", Title = "Disk .urdf/.ino/.gcode, Interactive Draw-Walls SLAM & Full Analog Lead-Lag + Class AB + Tach Servo", ActionKey = "robotics:Draw-Walls" });
            _allItems.Add(new PaletteItem { Tag = "DSP · V1/V2", Title = "Nonlinear SPICE NR + IC Vault, Free Breadboard, Drag Pole-Zero s/z, Convolution, ISO 10816 & IEC 61000", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · V3", Title = "Audio Modem + OTDR, PCM/Fresnel, EM Contour, .s2p LNA, Custom FDTD->S21, 6G THz Squint & Gerber", ActionKey = "rf:OTDR" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · V4", Title = "Analog Braitenberg Rover, H-Bridge X4, Dynamic URDF, Real Grid A* SLAM, RK4 Wrench, LCP & KRL", ActionKey = "robotics:Braitenberg" });
            _allItems.Add(new PaletteItem { Tag = "Offline · W1", Title = "Full Workspace v2 (.ocsproj), Offline Instructor Batch Grader (.ocslab -> ABET HTML/CSV) & Bilingual Guides", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "DSP · W2", Title = "Free Breadboard SPICE MNA, K-Map Quine-McCluskey + FSM Verilog, DTFT/Sinc, Block Diagram, JPEG/MDCT, GCC-PHAT & IEC 61000-4-30", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · W3", Title = "Real .s1p/.s2p OSL/SOLT VNA Cal, M-FSK/GMSK/DSSS/DFE/Gardner, 40GHz PCB W<->Z0, RF Cascade Spurs & GMP DPD/SAR/STAP", ActionKey = "rf:SOLT" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · W4", Title = "Full 3D 6-DOF RNE Computed Torque, 4-Bar Grashof + S-Curve, Dynamic D* Lite + Multi-Robot, Zhang/PBVS Vision & 4-Pt TCP", ActionKey = "robotics:6-DOF RNE" });
            _allItems.Add(new PaletteItem { Tag = "Offline · X1", Title = "Academic Course Tree (TVET..PhD), Offline SPICE Vault (LM741/NE555/74HC00), Run Notebook Diff & EN/FA", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "DSP · X2 IEEE", Title = "Step MNA/Thevenin/Phasor, 4-Bit ALU + 7-Seg, Parseval/BIBO, Polyphase QMF + SST, STM32 MISRA-C, 3-Ph PQ/EDF+ & Switched-Cap", ActionKey = "dsp:11E" });
            _allItems.Add(new PaletteItem { Tag = "RF · X3 IEEE/CISPR", Title = "Slotted Line SWR, TIMS 8-TP Bench, Coupler/Filter DXF, NLSE/ITU-R P.530, Micro-Doppler/OTFS, CISPR 32 LISN & 3D Sphere", ActionKey = "rf:Slotted-Line" });
            _allItems.Add(new PaletteItem { Tag = "Robotics · X4 ISO", Title = "8-Branch 6R IK & Singularity, Slider-Crank/Harmonic, Compliance Drag/C-Space, ORCA/HC-SR04, 3D Workcell ISO 9283 & Analog Servo", ActionKey = "robotics:ISO 9283" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "Oscilloscope — Live Analog CH1..CH4 (ScopeTapHub Master)", ActionKey = "scope" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "FFT Spectrum Analyzer & EMC Masks", ActionKey = "fft" });
            _allItems.Add(new PaletteItem { Tag = "Bench", Title = "Signal Lab — Arbitrary & Modulated Generator", ActionKey = "siglab" });
            _allItems.Add(new PaletteItem { Tag = "Hub", Title = "Lab Expansion Hub (Power, Health, AI, Visual Pipeline)", ActionKey = "hub" });
        }

        private void RefreshList(string q)
        {
            ResultsList.Items.Clear();
            string query = (q ?? "").Trim();
            for (int i = 0; i < _allItems.Count; i++)
            {
                PaletteItem item = _allItems[i];
                if (query.Length == 0 || item.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    ResultsList.Items.Add(item);
            }
            if (ResultsList.Items.Count > 0) ResultsList.SelectedIndex = 0;
        }

        private void OnQueryChanged(object sender, TextChangedEventArgs e)
        {
            RefreshList(QueryBox.Text);
        }

        private void OnQueryKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down && ResultsList.SelectedIndex + 1 < ResultsList.Items.Count)
                ResultsList.SelectedIndex++;
            else if (e.Key == Key.Up && ResultsList.SelectedIndex > 0)
                ResultsList.SelectedIndex--;
        }

        private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            AcceptSelection();
        }

        private void OnOpenClick(object sender, RoutedEventArgs e)
        {
            AcceptSelection();
        }

        private void AcceptSelection()
        {
            var item = ResultsList.SelectedItem as PaletteItem;
            if (item != null)
            {
                SelectedActionKey = item.ActionKey;
                DialogResult = true;
            }
        }
    }
}
