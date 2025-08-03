using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GeographyQuizGame
{
    public abstract class Question
    {
        public int Id { get; set; }
        public string Text { get; set; }
        public abstract bool CheckAnswer(object userAnswer);
        public abstract string GetCorrectAnswer();
    }

    public class MultipleChoiceQuestion : Question
    {
        public List<string> Options { get; } = new List<string>();
        public int CorrectOptionIndex { get; set; }

        public override bool CheckAnswer(object userAnswer)
        {
            return userAnswer is int selectedIndex && selectedIndex == CorrectOptionIndex;
        }

        public override string GetCorrectAnswer()
        {
            return Options[CorrectOptionIndex];
        }
    }

    public class OpenEndedQuestion : Question
    {
        public List<string> AcceptableAnswers { get; } = new List<string>();

        public override bool CheckAnswer(object userAnswer)
        {
            return userAnswer is string answer &&
                   AcceptableAnswers.Any(a => a.Equals(answer, StringComparison.OrdinalIgnoreCase));
        }

        public override string GetCorrectAnswer()
        {
            return string.Join(" or ", AcceptableAnswers);
        }
    }

    public class TrueFalseQuestion : Question
    {
        public bool CorrectAnswer { get; set; }

        public override bool CheckAnswer(object userAnswer)
        {
            return userAnswer is bool answer && answer == CorrectAnswer;
        }

        public override string GetCorrectAnswer()
        {
            return CorrectAnswer ? "True" : "False";
        }
    }

    public class QuizManager
    {
        private readonly List<Question> _questions = new List<Question>();
        private readonly Stopwatch _stopwatch = new Stopwatch();
        private int _currentQuestionIndex;
        private int _score;

        public IReadOnlyList<Question> Questions => _questions.AsReadOnly();
        public TimeSpan ElapsedTime => _stopwatch.Elapsed;
        public bool IsLastQuestion => _currentQuestionIndex == _questions.Count - 1;

        public void AddQuestion(Question question)
        {
            question.Id = _questions.Count + 1;
            _questions.Add(question);
        }

        public void RemoveQuestion(int id)
        {
            var question = _questions.FirstOrDefault(q => q.Id == id);
            if (question != null) _questions.Remove(question);
        }

        public void UpdateQuestion(int id, Question updatedQuestion)
        {
            var index = _questions.FindIndex(q => q.Id == id);
            if (index >= 0)
            {
                updatedQuestion.Id = id;
                _questions[index] = updatedQuestion;
            }
        }

        public void StartGame()
        {
            _currentQuestionIndex = 0;
            _score = 0;
            _stopwatch.Restart();
        }

        public bool CheckCurrentQuestion(object answer)
        {
            if (_currentQuestionIndex >= _questions.Count) return false;

            var correct = _questions[_currentQuestionIndex].CheckAnswer(answer);
            if (correct) _score++;

            _currentQuestionIndex++;
            return correct;
        }

        public bool HasNextQuestion => _currentQuestionIndex < _questions.Count;
        public int CurrentQuestionId => _currentQuestionIndex < _questions.Count ? _questions[_currentQuestionIndex].Id : -1;
        public int Score => _score;
        public int TotalQuestions => _questions.Count;

        public void SaveQuestionsToFile(string filePath)
        {
            try
            {
                using (var writer = new StreamWriter(filePath))
                {
                    foreach (var question in _questions)
                    {
                        if (question is MultipleChoiceQuestion mcq)
                        {
                            writer.WriteLine($"MCQ|{mcq.Id}|{mcq.Text}|{mcq.CorrectOptionIndex}|{string.Join("|", mcq.Options)}");
                        }
                        else if (question is OpenEndedQuestion oeq)
                        {
                            writer.WriteLine($"OEQ|{oeq.Id}|{oeq.Text}|{string.Join("|", oeq.AcceptableAnswers)}");
                        }
                        else if (question is TrueFalseQuestion tfq)
                        {
                            writer.WriteLine($"TFQ|{tfq.Id}|{tfq.Text}|{tfq.CorrectAnswer}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving questions: {ex.Message}");
            }
        }

        public void LoadQuestionsFromFile(string filePath)
        {
            try
            {
                _questions.Clear();

                if (!File.Exists(filePath)) return;

                foreach (var line in File.ReadAllLines(filePath))
                {
                    var parts = line.Split('|');
                    if (parts.Length < 3) continue;

                    Question question = null;
                    var type = parts[0];
                    var id = int.Parse(parts[1]);
                    var text = parts[2];

                    switch (type)
                    {
                        case "MCQ":
                            var correctIndex = int.Parse(parts[3]);
                            var options = parts.Skip(4).ToList();
                            question = new MultipleChoiceQuestion
                            {
                                Id = id,
                                Text = text,
                                CorrectOptionIndex = correctIndex
                            };
                            ((MultipleChoiceQuestion)question).Options.AddRange(options);
                            break;

                        case "OEQ":
                            var answers = parts.Skip(3).ToList();
                            question = new OpenEndedQuestion
                            {
                                Id = id,
                                Text = text
                            };
                            ((OpenEndedQuestion)question).AcceptableAnswers.AddRange(answers);
                            break;

                        case "TFQ":
                            var correctAnswer = bool.Parse(parts[3]);
                            question = new TrueFalseQuestion
                            {
                                Id = id,
                                Text = text,
                                CorrectAnswer = correctAnswer
                            };
                            break;
                    }

                    if (question != null)
                    {
                        _questions.Add(question);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading questions: {ex.Message}");
            }
        }
    }

    public partial class MainForm : Form
    {
        private readonly QuizManager _quizManager = new QuizManager();
        private int _editQuestionId = -1;
        private ListBox _questionListBox;
        private Panel resultPanel;
        private Label lblScore;
        private Label lblTime;
        private Panel questionPanel;

        public MainForm()
        {
            InitializeComponent();
            SetupTabs();
        }

        private void SetupTabs()
        {
            var tabControl = new TabControl { Dock = DockStyle.Fill };
            Controls.Add(tabControl);

            var createTab = new TabPage("Create Questions");
            tabControl.TabPages.Add(createTab);
            SetupCreateTab(createTab);

            var playTab = new TabPage("Play Game");
            tabControl.TabPages.Add(playTab);
            SetupPlayTab(playTab);
        }

        private void SetupCreateTab(TabPage tab)
        {
            _questionListBox = new ListBox
            {
                Dock = DockStyle.Left,
                Width = 300,
                DisplayMember = "Text"
            };
            tab.Controls.Add(_questionListBox);

            var panel = new Panel { Dock = DockStyle.Right, Width = 200 };
            tab.Controls.Add(panel);

            var btnAdd = new Button { Text = "Add Question", Dock = DockStyle.Top };
            btnAdd.Click += (s, e) => ShowQuestionForm();
            panel.Controls.Add(btnAdd);

            var btnEdit = new Button { Text = "Edit Question", Dock = DockStyle.Top };
            btnEdit.Click += (s, e) =>
            {
                if (_questionListBox.SelectedItem is Question question)
                    ShowQuestionForm(question);
            };
            panel.Controls.Add(btnEdit);

            var btnDelete = new Button { Text = "Delete Question", Dock = DockStyle.Top };
            btnDelete.Click += (s, e) =>
            {
                if (_questionListBox.SelectedItem is Question question)
                {
                    _quizManager.RemoveQuestion(question.Id);
                    RefreshQuestionList();
                }
            };
            panel.Controls.Add(btnDelete);

            // Thêm nút Save to File
            var btnSaveToFile = new Button { Text = "Save to File", Dock = DockStyle.Top };
            btnSaveToFile.Click += (s, e) =>
            {
                var saveDialog = new SaveFileDialog
                {
                    Filter = "Text files (*.txt)|*.txt",
                    DefaultExt = "txt",
                    FileName = "questions.txt"
                };

                if (saveDialog.ShowDialog() == DialogResult.OK)
                {
                    _quizManager.SaveQuestionsToFile(saveDialog.FileName);
                    MessageBox.Show("Questions saved successfully!");
                }
            };
            panel.Controls.Add(btnSaveToFile);

            // Thêm nút Load from File
            var btnLoadFromFile = new Button { Text = "Load from File", Dock = DockStyle.Top };
            btnLoadFromFile.Click += (s, e) =>
            {
                var openDialog = new OpenFileDialog
                {
                    Filter = "Text files (*.txt)|*.txt",
                    DefaultExt = "txt",
                    FileName = "questions.txt"
                };

                if (openDialog.ShowDialog() == DialogResult.OK)
                {
                    _quizManager.LoadQuestionsFromFile(openDialog.FileName);
                    RefreshQuestionList();
                    MessageBox.Show("Questions loaded successfully!");
                }
            };
            panel.Controls.Add(btnLoadFromFile);

            // Tự động tải câu hỏi từ file mặc định khi khởi động
            string defaultFile = Path.Combine(Application.StartupPath, "questions.txt");
            if (File.Exists(defaultFile))
            {
                _quizManager.LoadQuestionsFromFile(defaultFile);
            }

            RefreshQuestionList();
        }

        private void ShowQuestionForm(Question question = null)
        {
            _editQuestionId = question?.Id ?? -1;
            var form = new Form { Text = question == null ? "Add Question" : "Edit Question", Size = new Size(400, 400) };

            var cmbType = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbType.Items.AddRange(new[] { "Multiple Choice", "Open Ended", "True/False" });
            form.Controls.Add(cmbType);

            var txtQuestion = new TextBox { Dock = DockStyle.Top, Multiline = true, Height = 80 };
            form.Controls.Add(txtQuestion);

            var specialPanel = new Panel { Dock = DockStyle.Top, Height = 200 };
            form.Controls.Add(specialPanel);

            var btnSave = new Button { Text = "Save", Dock = DockStyle.Bottom };
            btnSave.Click += (s, e) => SaveQuestion(form, cmbType, txtQuestion, specialPanel);
            form.Controls.Add(btnSave);

            if (question != null)
            {
                txtQuestion.Text = question.Text;

                if (question is MultipleChoiceQuestion mcq)
                {
                    cmbType.SelectedIndex = 0;
                    SetupMultipleChoicePanel(specialPanel, mcq);
                }
                else if (question is OpenEndedQuestion oeq)
                {
                    cmbType.SelectedIndex = 1;
                    SetupOpenEndedPanel(specialPanel, oeq);
                }
                else if (question is TrueFalseQuestion tfq)
                {
                    cmbType.SelectedIndex = 2;
                    SetupTrueFalsePanel(specialPanel, tfq);
                }
            }
            else
            {
                cmbType.SelectedIndex = 0;
                SetupMultipleChoicePanel(specialPanel, null);
            }

            cmbType.SelectedIndexChanged += (s, e) => UpdateSpecialPanel(cmbType, specialPanel);
            form.ShowDialog();
        }

        private void UpdateSpecialPanel(ComboBox cmbType, Panel panel)
        {
            panel.Controls.Clear();
            switch (cmbType.SelectedIndex)
            {
                case 0: SetupMultipleChoicePanel(panel); break;
                case 1: SetupOpenEndedPanel(panel); break;
                case 2: SetupTrueFalsePanel(panel); break;
            }
        }

        private void SetupMultipleChoicePanel(Panel panel, MultipleChoiceQuestion mcq = null)
        {
            panel.Controls.Clear();
            var optionBoxes = new List<TextBox>();
            for (int i = 0; i < 4; i++)
            {
                var txtOption = new TextBox { Dock = DockStyle.Top };
                txtOption.Tag = $"Option {4 - i}";
                if (mcq != null && i < mcq.Options.Count) txtOption.Text = mcq.Options[i];
                optionBoxes.Insert(0, txtOption);
                panel.Controls.Add(txtOption);
            }

            var cmbCorrect = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbCorrect.Items.AddRange(new[] { "Option 1", "Option 2", "Option 3", "Option 4" });
            if (mcq != null) cmbCorrect.SelectedIndex = mcq.CorrectOptionIndex;
            else cmbCorrect.SelectedIndex = 0;
            panel.Controls.Add(cmbCorrect);
        }

        private void SetupOpenEndedPanel(Panel panel, OpenEndedQuestion oeq = null)
        {
            panel.Controls.Clear();
            var txtAnswers = new TextBox { Dock = DockStyle.Fill, Multiline = true };
            if (oeq != null) txtAnswers.Text = string.Join("\n", oeq.AcceptableAnswers);
            panel.Controls.Add(txtAnswers);
        }

        private void SetupTrueFalsePanel(Panel panel, TrueFalseQuestion tfq = null)
        {
            panel.Controls.Clear();
            var cmbAnswer = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbAnswer.Items.AddRange(new[] { "True", "False" });
            if (tfq != null) cmbAnswer.SelectedIndex = tfq.CorrectAnswer ? 0 : 1;
            else cmbAnswer.SelectedIndex = 0;
            panel.Controls.Add(cmbAnswer);
        }

        private void SaveQuestion(Form form, ComboBox cmbType, TextBox txtQuestion, Panel specialPanel)
        {
            Question question = null;

            if (cmbType.SelectedIndex == -1)
            {
                MessageBox.Show("Please select question type.");
                return;
            }

            if (string.IsNullOrWhiteSpace(txtQuestion.Text))
            {
                MessageBox.Show("Please enter the question text.");
                return;
            }

            switch (cmbType.SelectedIndex)
            {
                case 0:
                    var optionBoxes = specialPanel.Controls.OfType<TextBox>().ToList();
                    var options = optionBoxes.Select(t => t.Text.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList();
                    var cmbCorrect = specialPanel.Controls.OfType<ComboBox>().FirstOrDefault();

                    if (options.Count != 4)
                    {
                        MessageBox.Show("Please enter all 4 options.");
                        return;
                    }
                    if (cmbCorrect == null || cmbCorrect.SelectedIndex < 0)
                    {
                        MessageBox.Show("Please select the correct option.");
                        return;
                    }

                    question = new MultipleChoiceQuestion
                    {
                        Text = txtQuestion.Text,
                        CorrectOptionIndex = cmbCorrect.SelectedIndex
                    };
                    ((MultipleChoiceQuestion)question).Options.AddRange(options);
                    break;

                case 1:
                    var txtAnswers = specialPanel.Controls.OfType<TextBox>().FirstOrDefault();
                    var answers = txtAnswers?.Text.Split('\n').Select(a => a.Trim()).Where(a => !string.IsNullOrEmpty(a)).ToList();

                    if (answers == null || !answers.Any())
                    {
                        MessageBox.Show("Please enter at least one acceptable answer.");
                        return;
                    }

                    question = new OpenEndedQuestion { Text = txtQuestion.Text };
                    ((OpenEndedQuestion)question).AcceptableAnswers.AddRange(answers);
                    break;

                case 2:
                    var cmbAnswer = specialPanel.Controls.OfType<ComboBox>().FirstOrDefault();
                    if (cmbAnswer == null || cmbAnswer.SelectedIndex < 0)
                    {
                        MessageBox.Show("Please select True or False.");
                        return;
                    }
                    question = new TrueFalseQuestion
                    {
                        Text = txtQuestion.Text,
                        CorrectAnswer = cmbAnswer.SelectedIndex == 0
                    };
                    break;
            }

            if (question != null)
            {
                if (_editQuestionId > 0)
                    _quizManager.UpdateQuestion(_editQuestionId, question);
                else
                    _quizManager.AddQuestion(question);

                RefreshQuestionList();
                form.Close();
            }
        }

        private void RefreshQuestionList()
        {
            _questionListBox.DataSource = null;
            _questionListBox.DisplayMember = "Text";
            _questionListBox.DataSource = _quizManager.Questions;
        }

        private void SetupPlayTab(TabPage tab)
        {
            questionPanel = new Panel { Dock = DockStyle.Fill, Visible = false };
            tab.Controls.Add(questionPanel);

            var lblQuestion = new Label { Dock = DockStyle.Top, Height = 80, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
            questionPanel.Controls.Add(lblQuestion);

            var answerPanel = new Panel { Dock = DockStyle.Top, Height = 150 };
            questionPanel.Controls.Add(answerPanel);

            var btnNext = new Button { Text = "Next", Dock = DockStyle.Bottom, Height = 40, Name = "btnNext" };
            questionPanel.Controls.Add(btnNext);

            resultPanel = new Panel { Dock = DockStyle.Fill, Visible = false };
            tab.Controls.Add(resultPanel);

            lblScore = new Label { Dock = DockStyle.Top, Height = 40, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
            resultPanel.Controls.Add(lblScore);

            lblTime = new Label { Dock = DockStyle.Top, Height = 40, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
            resultPanel.Controls.Add(lblTime);

            var btnShowAnswers = new Button { Text = "Show Correct Answers", Dock = DockStyle.Top, Height = 40 };
            btnShowAnswers.Click += (s, e) => ShowCorrectAnswers();
            resultPanel.Controls.Add(btnShowAnswers);

            var btnRestart = new Button { Text = "Play Again", Dock = DockStyle.Top, Height = 40 };
            btnRestart.Click += (s, e) => StartQuiz(lblQuestion, answerPanel, btnNext);
            resultPanel.Controls.Add(btnRestart);

            var btnExit = new Button { Text = "Exit", Dock = DockStyle.Top, Height = 40 };
            btnExit.Click += (s, e) => Application.Exit();
            resultPanel.Controls.Add(btnExit);

            var btnStart = new Button { Text = "Start Quiz", Dock = DockStyle.Fill, Height = 60 };
            btnStart.Click += (s, e) => StartQuiz(lblQuestion, answerPanel, btnNext);
            tab.Controls.Add(btnStart);

            btnNext.Click += (s, e) => ProcessAnswer(lblQuestion, answerPanel, btnNext);
        }

        private void StartQuiz(Label lblQuestion, Panel answerPanel, Button btnNext)
        {
            // Tự động tải câu hỏi từ file mặc định nếu chưa có câu hỏi
            if (_quizManager.Questions.Count == 0)
            {
                string defaultFile = Path.Combine(Application.StartupPath, "questions.txt");
                if (File.Exists(defaultFile))
                {
                    _quizManager.LoadQuestionsFromFile(defaultFile);
                }

                if (_quizManager.Questions.Count == 0)
                {
                    MessageBox.Show("Please add questions first or make sure questions.txt exists!");
                    return;
                }
            }

            questionPanel.Visible = true;
            resultPanel.Visible = false;
            _quizManager.StartGame();
            ShowCurrentQuestion(lblQuestion, answerPanel, btnNext);
        }

        private void ShowCurrentQuestion(Label lblQuestion, Panel answerPanel, Button btnNext)
        {
            answerPanel.Controls.Clear();

            if (_quizManager.CurrentQuestionId <= 0 || _quizManager.CurrentQuestionId > _quizManager.Questions.Count)
            {
                ShowResults();
                return;
            }

            var question = _quizManager.Questions[_quizManager.CurrentQuestionId - 1];
            lblQuestion.Text = question.Text;

            if (question is MultipleChoiceQuestion mcq)
            {
                var group = new GroupBox { Dock = DockStyle.Fill };
                for (int i = mcq.Options.Count - 1; i >= 0; i--)
                {
                    var radio = new RadioButton { Text = mcq.Options[i], Dock = DockStyle.Top };
                    group.Controls.Add(radio);
                }
                answerPanel.Controls.Add(group);
            }
            else if (question is OpenEndedQuestion)
            {
                var txtAnswer = new TextBox { Dock = DockStyle.Fill };
                answerPanel.Controls.Add(txtAnswer);
            }
            else if (question is TrueFalseQuestion)
            {
                var group = new GroupBox { Dock = DockStyle.Fill };
                var radioTrue = new RadioButton { Text = "True", Dock = DockStyle.Top };
                var radioFalse = new RadioButton { Text = "False", Dock = DockStyle.Top };
                group.Controls.Add(radioFalse);
                group.Controls.Add(radioTrue);
                answerPanel.Controls.Add(group);
            }

            btnNext.Text = _quizManager.IsLastQuestion ? "Submit" : "Next";
        }

        private void ProcessAnswer(Label lblQuestion, Panel answerPanel, Button btnNext)
        {
            var answer = GetAnswerFromUI(answerPanel);

            if (btnNext.Text == "Submit")
            {
                _quizManager.CheckCurrentQuestion(answer);
                ShowResults();
                return;
            }

            _quizManager.CheckCurrentQuestion(answer);

            if (_quizManager.HasNextQuestion)
            {
                ShowCurrentQuestion(lblQuestion, answerPanel, btnNext);
            }
            else
            {
                ShowResults();
            }
        }

        private object GetAnswerFromUI(Panel answerPanel)
        {
            if (answerPanel.Controls.Count == 0) return null;

            if (answerPanel.Controls[0] is GroupBox groupBox)
            {
                var radios = groupBox.Controls.OfType<RadioButton>().ToList();
                for (int i = 0; i < radios.Count; i++)
                {
                    if (radios[i].Checked)
                    {
                        if (radios.Count == 2) // True/False
                            return i == 1; // True là index 1, False là index 0
                        return radios.Count - 1 - i; // Multiple choice
                    }
                }
            }
            else if (answerPanel.Controls[0] is TextBox textBox)
            {
                return textBox.Text;
            }

            return null;
        }

        private void ShowResults()
        {
            questionPanel.Visible = false;
            resultPanel.Visible = true;

            lblScore.Text = $"Score: {_quizManager.Score}/{_quizManager.TotalQuestions}";
            lblTime.Text = $"Time: {_quizManager.ElapsedTime.TotalSeconds:0} seconds";
        }

        private void ShowCorrectAnswers()
        {
            var form = new Form { Text = "Correct Answers", Size = new Size(500, 400) };
            var listBox = new ListBox { Dock = DockStyle.Fill };

            foreach (var question in _quizManager.Questions)
            {
                listBox.Items.Add($"Q{question.Id}: {question.Text}");
                listBox.Items.Add($"  Correct: {question.GetCorrectAnswer()}");
                listBox.Items.Add("");
            }

            form.Controls.Add(listBox);
            form.ShowDialog();
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        private void InitializeComponent()
        {
            // Khởi tạo giao diện
        }
    }
}