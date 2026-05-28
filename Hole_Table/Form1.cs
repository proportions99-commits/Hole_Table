using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Hole_Table.Catia;
using Hole_Table.Models;

namespace Hole_Table
{
    public partial class Form1 : Form
    {
        private dynamic _catia;
        private CatiaHoleService _holeService;

        public Form1()
        {
            InitializeComponent();
            radioButton1.Checked = true;
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            Text = "Hole Table - CATIA V5";
            if (!CatiaConnector.TryConnect(out _catia, out string err))
            {
                MessageBox.Show(
                    "CATIA bağlantısı kurulamadı.\n" + err + "\n\nCATIA V5 açıkken programı yeniden başlatın.",
                    "Bağlantı",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                button1.Enabled = false;
                button2.Enabled = false;
                return;
            }

            _holeService = new CatiaHoleService(_catia);
        }

        private void button1_Click(object sender, EventArgs e)
        {
            RunTableWorkflow(isUpdate: false);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            RunTableWorkflow(isUpdate: true);
        }

        private void RunTableWorkflow(bool isUpdate)
        {
            if (_holeService == null)
            {
                MessageBox.Show("CATIA bağlantısı yok.", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!radioButton1.Checked && !radioButton2.Checked)
            {
                MessageBox.Show("Lütfen X Axis veya Y Axis seçin.", "Eksen", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool usePartX = radioButton1.Checked;

            if (!_holeService.ValidateActiveDrawing(out dynamic drawingDoc, out string drawErr))
            {
                MessageBox.Show(drawErr, "Çizim", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            HoleTableSession existing = null;
            if (isUpdate)
            {
                existing = _holeService.LoadSession(drawingDoc);
                if (existing == null)
                {
                    MessageBox.Show(
                        "Bu çizimde kayıtlı delik tablosu bulunamadı. Önce New Table ile tablo oluşturun.",
                        "Update",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }
            }

            Hide();
            try
            {
                if (!_holeService.PromptViewAndDatumEdges(
                    out dynamic view,
                    out dynamic edge1,
                    out dynamic edge2,
                    out string selErr))
                {
                    MessageBox.Show(selErr, "Seçim", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                string viewName = _holeService.GetViewDisplayName(view);
                List<HoleRecord> holes;
                string partPath = existing?.PartDocumentPath ?? "";

                if (isUpdate)
                {
                    holes = _holeService.ProcessUpdate(
                        drawingDoc, view, edge1, edge2, usePartX, existing, out string readErr);
                    if (!string.IsNullOrEmpty(readErr) && (holes == null || holes.Count == 0))
                    {
                        MessageBox.Show(readErr, "Delik okuma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    _holeService.ReadHolesFromView(view, edge1, edge2, usePartX, out partPath, out _);
                }
                else
                {
                    holes = _holeService.ReadHolesFromView(
                        view, edge1, edge2, usePartX, out partPath, out string readErr);
                    if (holes.Count == 0)
                    {
                        MessageBox.Show(readErr, "Delik okuma", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    holes = Services.HoleMatcher.AssignNewNumbers(holes);
                }

                string result = _holeService.CreateOrUpdateTable(
                    drawingDoc,
                    view,
                    viewName,
                    holes,
                    isUpdate,
                    existing,
                    usePartX,
                    edge1,
                    edge2,
                    out HoleTableSession session,
                    out string tableErr,
                    partPath);

                if (result != "OK")
                {
                    MessageBox.Show(tableErr, "Tablo", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                int active = 0, deleted = 0;
                foreach (var h in holes)
                {
                    if (h.IsDeleted) deleted++;
                    else active++;
                }

                MessageBox.Show(
                    string.Format(
                        "{0} tamamlandı.\nGörünüm: {1}\nAktif delik: {2}\nSilinen (tire): {3}",
                        isUpdate ? "Update Table" : "New Table",
                        viewName,
                        active,
                        deleted),
                    "Hole Table",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Show();
                BringToFront();
            }
        }
    }
}
