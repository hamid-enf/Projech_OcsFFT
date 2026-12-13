using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void ShowRuntimeBalance(TransientResult run)
        {
            ShowRuntimeThermalEvidence(run);
            if(RuntimeBalanceText==null) return;
            var balance=run?.InstantaneousBalance;
            if(balance==null) { RuntimeBalanceText.Text="No accepted branch balance is available."; return; }
            RuntimeBalanceText.Text=(run.Ok?"":"FAULTED TRAJECTORY · LAST ACCEPTED EVIDENCE ONLY · ")+"Instantaneous accepted t="+balance.PhysicalSeconds.ToString("G7",CultureInfo.InvariantCulture)
                +" s · source terminal absorption "+BalanceNumber(balance.SourceTerminalAbsorbedPowerWatts)+" W · R "+BalanceNumber(balance.ResistorAbsorbedPowerWatts)
                +" W · diode "+BalanceNumber(balance.DiodeAbsorbedPowerWatts)+" W · C/L "+BalanceNumber(balance.StorageAbsorbedPowerWatts)
                +" W\nΣ known P "+BalanceNumber(balance.KnownTotalAbsorbedPowerWatts)+" W · relative power residual "+BalanceNumber(balance.RelativePowerResidual)
                +" · max complete-node relative KCL "+BalanceNumber(balance.MaximumRelativeKclResidual)
                +" · "+balance.UndeterminedCurrentBranchCount+" undetermined branch current(s). This is NOT integrated energy accuracy or hardware calibration.";
            var step=run.LastStepWork;
            if(step!=null)
                RuntimeBalanceText.Text+="\nLast accepted interval "+BalanceNumber(step.StartSeconds)+"…"+BalanceNumber(step.EndSeconds)
                    +" s · "+step.Method+" endpoint work: energy residual "+BalanceNumber(step.KnownEnergyAccountingResidualJoules)
                    +" J · storage quadrature defect "+BalanceNumber(step.KnownStorageQuadratureDefectJoules)
                    +" J · "+step.UnavailableWorkBranchCount+" unavailable branch work(s)"
                    +(step.StartsAtAcceptedLawBoundary?" · LAW-BOUNDARY ENDPOINTS":"")+". Not exact physical loss.";
            var ledger=run.WorkLedger;
            if(ledger!=null)
                RuntimeBalanceText.Text+="\nAccepted ledger: "+ledger.AcceptedIntervalCount+" intervals · source terminal absorbed "
                    +BalanceNumber(ledger.KnownSourceTerminalAbsorbedWorkJoules)+" J · resistor "+BalanceNumber(ledger.KnownResistorAbsorbedWorkJoules)
                    +" J · diode "+BalanceNumber(ledger.KnownDiodeAbsorbedWorkJoules)+" J · Δ stored "+BalanceNumber(ledger.StoredEnergyChangeJoules)
                    +" J · residual "+BalanceNumber(ledger.KnownEnergyAccountingResidualJoules)+" J · "+ledger.UnavailableBranchWorkCount
                    +" unavailable work terms. Endpoint quadrature; no initial-state preparation work.";
        }

        private void OnExportRuntimeBalance(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            string temporary=null;
            try
            {
                var run=_runtimeLastPublished;
                // Never inspect the worker-owned session. An idle session can
                // supply its initial state even before the first display tick.
                if(!_runtimeBusy&&_runtimeSession!=null) run=_runtimeSession.Snapshot();
                var files=TransientBalanceExport.Create(run);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export one accepted instantaneous balance, not an energy accuracy certificate",
                    Filter="Accepted branch balance (*.zip)|*.zip",
                    DefaultExt=".zip",
                    AddExtension=true,
                    FileName="accepted-branch-balance.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".branch-balance-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    foreach(var entry in files)
                        using(var writer=new StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false))) writer.Write(entry.Value);
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                RuntimeBalanceText.Text="Exported accepted branch/node balance, latest interval work and qualified cumulative quadrature metadata at physical t="
                    +run.InstantaneousBalance.PhysicalSeconds.ToString("G9",CultureInfo.InvariantCulture)
                    +" s. Undetermined current/power cells are blank; integrated energy quadrature remains a separately qualified diagnostic.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                RuntimeBalanceText.Text="Balance export refused: "+ex.Message;
            }
            finally
            {
                if(temporary!=null)
                {
                    try { File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
        }

        private static string BalanceNumber(double? value)
        {
            return value.HasValue&&double.IsFinite(value.Value)?value.Value.ToString("G5",CultureInfo.InvariantCulture):"—";
        }
    }
}
