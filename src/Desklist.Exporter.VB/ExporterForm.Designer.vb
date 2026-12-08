<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class ExporterForm
    Inherits System.Windows.Forms.Form

    <System.Diagnostics.DebuggerNonUserCode()>
    Protected Overrides Sub Dispose(disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then components.Dispose()
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    Private components As System.ComponentModel.IContainer

    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        Me.lblDatabase = New System.Windows.Forms.Label()
        Me.txtDatabase = New System.Windows.Forms.TextBox()
        Me.btnBrowse = New System.Windows.Forms.Button()
        Me.lstSessions = New System.Windows.Forms.ListBox()
        Me.lblFormat = New System.Windows.Forms.Label()
        Me.cboFormat = New System.Windows.Forms.ComboBox()
        Me.btnExport = New System.Windows.Forms.Button()
        Me.btnExportAll = New System.Windows.Forms.Button()
        Me.statusStrip = New System.Windows.Forms.StatusStrip()
        Me.lblStatus = New System.Windows.Forms.ToolStripStatusLabel()
        Me.statusStrip.SuspendLayout()
        Me.SuspendLayout()
        '
        'lblDatabase
        '
        Me.lblDatabase.AutoSize = True
        Me.lblDatabase.Location = New System.Drawing.Point(12, 15)
        Me.lblDatabase.Name = "lblDatabase"
        Me.lblDatabase.Text = "&Database:"
        '
        'txtDatabase
        '
        Me.txtDatabase.Anchor = CType(System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Left Or System.Windows.Forms.AnchorStyles.Right, System.Windows.Forms.AnchorStyles)
        Me.txtDatabase.Location = New System.Drawing.Point(90, 12)
        Me.txtDatabase.Name = "txtDatabase"
        Me.txtDatabase.ReadOnly = True
        Me.txtDatabase.Size = New System.Drawing.Size(400, 23)
        Me.txtDatabase.TabIndex = 0
        '
        'btnBrowse
        '
        Me.btnBrowse.Anchor = CType(System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right, System.Windows.Forms.AnchorStyles)
        Me.btnBrowse.Location = New System.Drawing.Point(496, 11)
        Me.btnBrowse.Name = "btnBrowse"
        Me.btnBrowse.Size = New System.Drawing.Size(80, 25)
        Me.btnBrowse.TabIndex = 1
        Me.btnBrowse.Text = "&Open…"
        '
        'lstSessions
        '
        Me.lstSessions.Anchor = CType(System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left Or System.Windows.Forms.AnchorStyles.Right, System.Windows.Forms.AnchorStyles)
        Me.lstSessions.IntegralHeight = False
        Me.lstSessions.Location = New System.Drawing.Point(12, 45)
        Me.lstSessions.Name = "lstSessions"
        Me.lstSessions.SelectionMode = System.Windows.Forms.SelectionMode.MultiExtended
        Me.lstSessions.Size = New System.Drawing.Size(564, 260)
        Me.lstSessions.TabIndex = 2
        '
        'lblFormat
        '
        Me.lblFormat.Anchor = CType(System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left, System.Windows.Forms.AnchorStyles)
        Me.lblFormat.AutoSize = True
        Me.lblFormat.Location = New System.Drawing.Point(12, 319)
        Me.lblFormat.Name = "lblFormat"
        Me.lblFormat.Text = "&Format:"
        '
        'cboFormat
        '
        Me.cboFormat.Anchor = CType(System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left, System.Windows.Forms.AnchorStyles)
        Me.cboFormat.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
        Me.cboFormat.Location = New System.Drawing.Point(70, 315)
        Me.cboFormat.Name = "cboFormat"
        Me.cboFormat.Size = New System.Drawing.Size(140, 23)
        Me.cboFormat.TabIndex = 3
        '
        'btnExport
        '
        Me.btnExport.Anchor = CType(System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right, System.Windows.Forms.AnchorStyles)
        Me.btnExport.Location = New System.Drawing.Point(356, 314)
        Me.btnExport.Name = "btnExport"
        Me.btnExport.Size = New System.Drawing.Size(110, 25)
        Me.btnExport.TabIndex = 4
        Me.btnExport.Text = "&Export selected…"
        '
        'btnExportAll
        '
        Me.btnExportAll.Anchor = CType(System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right, System.Windows.Forms.AnchorStyles)
        Me.btnExportAll.Location = New System.Drawing.Point(472, 314)
        Me.btnExportAll.Name = "btnExportAll"
        Me.btnExportAll.Size = New System.Drawing.Size(104, 25)
        Me.btnExportAll.TabIndex = 5
        Me.btnExportAll.Text = "Export &all…"
        '
        'statusStrip
        '
        Me.statusStrip.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.lblStatus})
        Me.statusStrip.Name = "statusStrip"
        '
        'lblStatus
        '
        Me.lblStatus.Name = "lblStatus"
        Me.lblStatus.Text = "Open a Recapper database to begin."
        '
        'ExporterForm
        '
        Me.AcceptButton = Me.btnExport
        Me.AutoScaleDimensions = New System.Drawing.SizeF(7.0!, 15.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(588, 372)
        Me.Controls.Add(Me.lblDatabase)
        Me.Controls.Add(Me.txtDatabase)
        Me.Controls.Add(Me.btnBrowse)
        Me.Controls.Add(Me.lstSessions)
        Me.Controls.Add(Me.lblFormat)
        Me.Controls.Add(Me.cboFormat)
        Me.Controls.Add(Me.btnExport)
        Me.Controls.Add(Me.btnExportAll)
        Me.Controls.Add(Me.statusStrip)
        Me.MinimumSize = New System.Drawing.Size(500, 300)
        Me.Name = "ExporterForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen
        Me.Text = "Recapper Exporter"
        Me.statusStrip.ResumeLayout(False)
        Me.statusStrip.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()
    End Sub

    Friend WithEvents lblDatabase As System.Windows.Forms.Label
    Friend WithEvents txtDatabase As System.Windows.Forms.TextBox
    Friend WithEvents btnBrowse As System.Windows.Forms.Button
    Friend WithEvents lstSessions As System.Windows.Forms.ListBox
    Friend WithEvents lblFormat As System.Windows.Forms.Label
    Friend WithEvents cboFormat As System.Windows.Forms.ComboBox
    Friend WithEvents btnExport As System.Windows.Forms.Button
    Friend WithEvents btnExportAll As System.Windows.Forms.Button
    Friend WithEvents statusStrip As System.Windows.Forms.StatusStrip
    Friend WithEvents lblStatus As System.Windows.Forms.ToolStripStatusLabel
End Class
