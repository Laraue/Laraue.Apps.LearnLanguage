namespace Laraue.Apps.LearnLanguage.AppServices.Services.BotProfile;

/// <summary>
/// What Telegram shows about the bot: in search, on its profile and before the first /start. Users find the bot
/// mostly through Telegram search, which matches the name, so the name starts with what people search for in their
/// language. Telegram limits: name 64, short description 120, description 512 characters.
/// <para>
/// Change the texts only here. <see cref="BotProfileUpdater"/> compares them with what it set last time, not with
/// Telegram, so an edit made in @BotFather is not noticed and stays until the text here changes.
/// </para>
/// </summary>
/// <param name="LanguageCode">Two-letter code of the users who see the texts, an empty string for everyone else.</param>
public sealed record BotProfileTexts(string LanguageCode, string Name, string ShortDescription, string Description)
{
    /// <summary>
    /// The default texts and one set per translation language of the dictionary.
    /// </summary>
    public static IReadOnlyList<BotProfileTexts> All { get; } =
    [
        new(
            LanguageCode: string.Empty,
            Name: "Vocabulary Bot — Learn English Words",
            ShortDescription: "Learn English words in Telegram: quizzes on 6,000 words from A1 to C1 in 11 languages. Free, no signup.",
            Description: """
                A free bot for building your English vocabulary.
                • Short quizzes on nearly 6,000 words from A1 to C1
                • Translations into 11 languages
                • Daily reminders and progress stats
                • Weekly leaderboard and achievements
                No app to install, no account to create — just press Start.
                """),
        new(
            LanguageCode: "ru",
            Name: "Английские слова — Vocabulary Bot",
            ShortDescription: "Учите английские слова в Telegram: квизы на 6000 слов от A1 до C1. Бесплатно, без регистрации.",
            Description: """
                Бесплатный бот, чтобы учить английские слова и пополнять словарный запас.
                • Короткие квизы на почти 6 000 слов от A1 до C1
                • Перевод на русский и ещё 10 языков
                • Ежедневные напоминания и статистика прогресса
                • Еженедельный рейтинг и достижения
                Без установки и регистрации — нажмите «Старт».
                """),
        new(
            LanguageCode: "fr",
            Name: "Mots anglais — Vocabulary Bot",
            ShortDescription: "Apprenez des mots anglais sur Telegram : quiz sur 6 000 mots, du A1 au C1. Gratuit, sans inscription.",
            Description: """
                Un bot gratuit pour enrichir votre vocabulaire anglais.
                • Des quiz courts sur près de 6 000 mots, du A1 au C1
                • Traductions en français et dans 10 autres langues
                • Rappels quotidiens et statistiques de progression
                • Classement hebdomadaire et succès
                Rien à installer, aucun compte à créer — appuyez sur Démarrer.
                """),
        new(
            LanguageCode: "ja",
            Name: "英単語 — Vocabulary Bot",
            ShortDescription: "Telegramで英単語を学ぼう：A1〜C1の約6000語のクイズ。無料・登録不要。",
            Description: """
                英語の語彙を増やすための無料ボットです。
                • A1〜C1の約6000語を短いクイズで
                • 日本語を含む11言語の訳
                • 毎日のリマインダーと学習の統計
                • 週間ランキングと実績
                アプリのインストールもアカウント登録も不要。「開始」を押すだけです。
                """),
        new(
            LanguageCode: "es",
            Name: "Palabras en inglés — Vocabulary Bot",
            ShortDescription: "Aprende palabras en inglés en Telegram: tests de 6000 palabras del A1 al C1. Gratis y sin registro.",
            Description: """
                Un bot gratuito para ampliar tu vocabulario en inglés.
                • Tests cortos con casi 6000 palabras del A1 al C1
                • Traducción al español y a otros 10 idiomas
                • Recordatorios diarios y estadísticas de progreso
                • Clasificación semanal y logros
                Sin instalar nada ni crear una cuenta: pulsa Iniciar.
                """),
        new(
            LanguageCode: "de",
            Name: "Englische Vokabeln — Vocabulary Bot",
            ShortDescription: "Englische Vokabeln in Telegram lernen: Quiz zu 6.000 Wörtern von A1 bis C1. Kostenlos, ohne Anmeldung.",
            Description: """
                Ein kostenloser Bot, um deinen englischen Wortschatz aufzubauen.
                • Kurze Quiz zu fast 6.000 Wörtern von A1 bis C1
                • Übersetzungen ins Deutsche und in 10 weitere Sprachen
                • Tägliche Erinnerungen und Lernstatistik
                • Wöchentliche Bestenliste und Erfolge
                Keine App, kein Konto – einfach auf Starten tippen.
                """),
        new(
            LanguageCode: "zh",
            Name: "英语单词 — Vocabulary Bot",
            ShortDescription: "在 Telegram 里背英语单词：A1 到 C1 约 6000 词的小测验。免费，无需注册。",
            Description: """
                一个免费的英语词汇学习机器人。
                • 约 6000 个 A1–C1 单词的简短测验
                • 提供中文等 11 种语言的翻译
                • 每日提醒和学习统计
                • 每周排行榜和成就
                无需安装应用，无需注册账号——点击“开始”即可。
                """),
        new(
            LanguageCode: "hi",
            Name: "अंग्रेज़ी शब्द — Vocabulary Bot",
            ShortDescription: "Telegram पर अंग्रेज़ी शब्द सीखें: A1 से C1 तक लगभग 6000 शब्दों की क्विज़। मुफ़्त, बिना साइनअप।",
            Description: """
                अंग्रेज़ी शब्दावली बढ़ाने के लिए एक मुफ़्त बॉट।
                • A1 से C1 तक लगभग 6000 शब्दों पर छोटी क्विज़
                • हिंदी सहित 11 भाषाओं में अनुवाद
                • रोज़ाना रिमाइंडर और प्रगति के आँकड़े
                • साप्ताहिक लीडरबोर्ड और उपलब्धियाँ
                कोई ऐप इंस्टॉल नहीं, कोई अकाउंट नहीं — बस Start दबाएँ।
                """),
        new(
            LanguageCode: "uz",
            Name: "Inglizcha so‘zlar — Vocabulary Bot",
            ShortDescription: "Telegramda inglizcha so‘zlarni o‘rganing: A1–C1 darajadagi 6000 ta so‘z bo‘yicha testlar. Bepul.",
            Description: """
                Ingliz tili lug‘atini boyitish uchun bepul bot.
                • A1 dan C1 gacha qariyb 6000 ta so‘z bo‘yicha qisqa testlar
                • O‘zbek tili va yana 10 ta tilga tarjima
                • Kunlik eslatmalar va natijalar statistikasi
                • Haftalik reyting va yutuqlar
                Ilova o‘rnatish yoki ro‘yxatdan o‘tish shart emas — «Start» tugmasini bosing.
                """),
        new(
            LanguageCode: "ar",
            Name: "كلمات إنجليزية — Vocabulary Bot",
            ShortDescription: "تعلّم الكلمات الإنجليزية في تيليجرام: اختبارات لنحو 6000 كلمة من A1 إلى C1. مجانًا وبدون تسجيل.",
            Description: """
                بوت مجاني لتوسيع مفرداتك الإنجليزية.
                • اختبارات قصيرة لنحو 6000 كلمة من A1 إلى C1
                • ترجمة إلى العربية و10 لغات أخرى
                • تذكيرات يومية وإحصاءات التقدّم
                • لوحة صدارة أسبوعية وإنجازات
                لا حاجة لتثبيت تطبيق أو إنشاء حساب — فقط اضغط «ابدأ».
                """),
        new(
            LanguageCode: "fa",
            Name: "لغات انگلیسی — Vocabulary Bot",
            ShortDescription: "یادگیری لغات انگلیسی در تلگرام: آزمون‌های کوتاه برای حدود ۶۰۰۰ کلمه از A1 تا C1. رایگان و بدون ثبت‌نام.",
            Description: """
                رباتی رایگان برای افزایش دایره لغات انگلیسی.
                • آزمون‌های کوتاه برای حدود ۶۰۰۰ کلمه از A1 تا C1
                • ترجمه به فارسی و ۱۰ زبان دیگر
                • یادآوری روزانه و آمار پیشرفت
                • جدول رده‌بندی هفتگی و دستاوردها
                بدون نصب برنامه و بدون ساخت حساب — فقط «شروع» را بزنید.
                """),
        new(
            LanguageCode: "ka",
            Name: "ინგლისური სიტყვები — Vocabulary Bot",
            ShortDescription: "ისწავლე ინგლისური სიტყვები ტელეგრამში: ქვიზები 3000 სიტყვაზე A1-დან B1-მდე. უფასოდ, რეგისტრაციის გარეშე.",
            Description: """
                უფასო ბოტი ინგლისური ლექსიკის გასამდიდრებლად.
                • მოკლე ქვიზები 3000 სიტყვაზე A1-დან B1-მდე
                • თარგმანი ქართულად და კიდევ 10 ენაზე
                • ყოველდღიური შეხსენებები და პროგრესის სტატისტიკა
                • კვირის რეიტინგი და მიღწევები
                არაფრის დაყენება და ანგარიშის შექმნა არ არის საჭირო — უბრალოდ დააჭირე «Start»-ს.
                """),
    ];
}
