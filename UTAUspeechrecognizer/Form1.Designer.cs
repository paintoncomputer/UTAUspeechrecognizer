namespace UTAUspeechrecognizer
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            textBox1 = new TextBox();
            waveformPainter1 = new NAudio.Gui.WaveformPainter();
            SuspendLayout();
            // 
            // textBox1
            // 
            textBox1.BackColor = SystemColors.WindowFrame;
            textBox1.Location = new Point(12, 140);
            textBox1.Multiline = true;
            textBox1.Name = "textBox1";
            textBox1.ReadOnly = true;
            textBox1.Size = new Size(198, 298);
            textBox1.TabIndex = 0;
            // 
            // waveformPainter1
            // 
            waveformPainter1.BackColor = SystemColors.ControlDark;
            waveformPainter1.Location = new Point(12, 12);
            waveformPainter1.Name = "waveformPainter1";
            waveformPainter1.Size = new Size(198, 122);
            waveformPainter1.TabIndex = 1;
            waveformPainter1.Text = "waveformPainter1";
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(222, 450);
            Controls.Add(waveformPainter1);
            Controls.Add(textBox1);
            Name = "Form1";
            Text = "Form1";
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private TextBox textBox1;
        private NAudio.Gui.WaveformPainter waveformPainter1;
    }
}
