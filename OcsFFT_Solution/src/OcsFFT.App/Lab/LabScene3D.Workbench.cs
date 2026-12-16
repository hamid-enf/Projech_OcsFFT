using Enf.OcsFFT.Core.Lab.Editing;
// =====================================================================
// ENF OcsFFT — App / Lab / LabScene3D.Workbench.cs
// ---------------------------------------------------------------------
// R297 visual-workbench expansion.
// Static workshop geometry is cached separately from circuit geometry so
// moving a component does not rebuild the desk, instruments or 830 contacts.
// All dimensions are metres. This file contains presentation only: it never
// changes connectivity or computes an electrical result.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
