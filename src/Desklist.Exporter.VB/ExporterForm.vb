Imports System.IO
Imports Desklist.Core
Imports Desklist.Core.Export
Imports Desklist.Core.Models
Imports Desklist.Core.Storage

''' <summary>
''' Bulk exporter for Recapper sessions, written in VB.NET to show a WinForms tool
''' using the same C# Core library as the WPF and web apps.
''' </summary>
Public Class ExporterForm

    Private _store As DesklistStore

    ''' <summary>Wraps a session so the ListBox shows a readable line.</summary>
    Private NotInheritable Class SessionItem
        Public ReadOnly Property Session As Session

        Public Sub New(s As Session)
            Session = s
        End Sub

        Public Overrides Function ToString() As String
            Return $"{Session.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm}   {Session.Title}   ({SessionExporter.Clock(Session.DurationMs)})"
        End Function
    End Class

    Private Sub ExporterForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        cboFormat.DataSource = [Enum].GetValues(GetType(ExportFormat))
        If File.Exists(AppPaths.DatabasePath) Then OpenDatabase(AppPaths.DatabasePath)
        UpdateButtons()
    End Sub

    Private Sub btnBrowse_Click(sender As Object, e As EventArgs) Handles btnBrowse.Click
        Using dlg As New OpenFileDialog With {
            .Title = "Open Recapper database",
            .Filter = "Recapper database (*.db)|*.db|All files (*.*)|*.*",
            .InitialDirectory = AppPaths.DataDir
        }
            If dlg.ShowDialog(Me) = DialogResult.OK Then OpenDatabase(dlg.FileName)
        End Using
    End Sub

    Private Sub OpenDatabase(path As String)
        Try
            _store = New DesklistStore(path)
            txtDatabase.Text = path
            lstSessions.Items.Clear()
            For Each s In _store.ListSessions()
                lstSessions.Items.Add(New SessionItem(s))
            Next
            lblStatus.Text = $"{lstSessions.Items.Count} session(s)."
        Catch ex As Exception
            _store = Nothing
            MessageBox.Show(Me, "Could not open the database: " & ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
        UpdateButtons()
    End Sub

    Private Sub lstSessions_SelectedIndexChanged(sender As Object, e As EventArgs) Handles lstSessions.SelectedIndexChanged
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        btnExport.Enabled = _store IsNot Nothing AndAlso lstSessions.SelectedItems.Count > 0
        btnExportAll.Enabled = _store IsNot Nothing AndAlso lstSessions.Items.Count > 0
    End Sub

    Private Sub btnExport_Click(sender As Object, e As EventArgs) Handles btnExport.Click
        ExportItems(lstSessions.SelectedItems.Cast(Of SessionItem)().ToList())
    End Sub

    Private Sub btnExportAll_Click(sender As Object, e As EventArgs) Handles btnExportAll.Click
        ExportItems(lstSessions.Items.Cast(Of SessionItem)().ToList())
    End Sub

    Private Sub ExportItems(items As List(Of SessionItem))
        If items.Count = 0 Then Return
        Using dlg As New FolderBrowserDialog With {.Description = "Choose a folder for the exported files"}
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim format = CType(cboFormat.SelectedItem, ExportFormat)
            Dim written = 0
            Cursor = Cursors.WaitCursor
            Try
                For Each item In items
                    Dim s = item.Session
                    Dim content = SessionExporter.Export(format, s, _store.GetSegments(s.Id), _store.GetNotes(s.Id)?.Markdown)
                    Dim target = UniquePath(dlg.SelectedPath, SessionExporter.SafeFileName(s.Title), SessionExporter.FileExtension(format))
                    File.WriteAllText(target, content)
                    written += 1
                Next
                lblStatus.Text = $"Exported {written} file(s) to {dlg.SelectedPath}."
            Catch ex As IOException
                MessageBox.Show(Me, $"Stopped after {written} file(s): {ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
            Finally
                Cursor = Cursors.Default
            End Try
        End Using
    End Sub

    ''' <summary>Never overwrite: "Weekly sync.md", "Weekly sync (2).md", ...</summary>
    Friend Shared Function UniquePath(folder As String, name As String, ext As String) As String
        Dim candidate = Path.Combine(folder, name & ext)
        Dim n = 2
        While File.Exists(candidate)
            candidate = Path.Combine(folder, $"{name} ({n}){ext}")
            n += 1
        End While
        Return candidate
    End Function

End Class
