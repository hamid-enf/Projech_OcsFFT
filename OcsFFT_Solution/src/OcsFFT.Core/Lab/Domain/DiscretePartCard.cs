using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum DiscretePropertyState { Modelled, Declared, Unavailable, Warning }
    public sealed class DiscretePropertyRow
    {
        public string Name { get; }
        public string Value { get; }
        public string Unit { get; }
        public string Note { get; }
        public DiscretePropertyState State { get; }
        public DiscretePropertyRow(string name,string value,string unit,string note,DiscretePropertyState state)
        {
            Name=name; Value=value; Unit=unit; Note=note; State=state;
        }
    }
    public sealed class DiscretePropertySection
    {
        public string Title { get; }
        public IReadOnlyList<DiscretePropertyRow> Rows { get; }
        internal DiscretePropertySection(string title,List<DiscretePropertyRow> rows)
        {
            Title=title; Rows=new ReadOnlyCollection<DiscretePropertyRow>(rows);
        }
    }
    /// <summary>Presentation data reads actual supported values. A missing
    /// rating or model effect remains missing rather than a family default.</summary>
    public sealed partial class DiscretePartCard
    {
        public string Title { get; }
        public string FamilyTitle { get; }
        public string EvidenceTitle { get; }
        public string Summary { get; }
        public string Polarity { get; }
        public string ModelContract { get; }
        public bool SourceBound { get; }
        public bool Modified { get; }
        public IReadOnlyList<DiscretePropertySection> Sections { get; }
        private readonly List<DiscretePropertySection> _sections=new List<DiscretePropertySection>();
        private DiscretePartCard(PartTemplate template,PartValue value)
        {
            if(template==null||template.IsSource||value?.Primary==null)
                throw new ArgumentException("A supported configured discrete component is required.");
            var family=DiscretePartSelection.FamilyOf(template);
            var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
            SourceBound=value.SourceDefinition!=null;
            Modified=SourceBound&&!value.SourceDefinition.HasOriginalElectricalValues(value);
            Title=SourceBound?value.SourceDefinition.Manufacturer+" / "+value.SourceDefinition.PartNumber:template.TechnologyName;
            FamilyTitle=family==DiscreteFamily.Capacitor?"خازن":family==DiscreteFamily.Inductor?"سلف":family==DiscreteFamily.Diode?"دیود":family==DiscreteFamily.Led?"دیود نورانی":"مقاومت";
            EvidenceTitle=SourceBound?(Modified?"اطلاعات منبع با مدل الکتریکی ویرایش‌شده":"اطلاعات منبع، اظهارشده توسط کاربر"):"مدل آموزشی عمومی؛ بدون شمارهٔ سازنده";
            Summary=profile?.Description??"مدل پارامتریک دوپایه با مقادیر قابل تنظیم؛ محدودهٔ اعتبار باید جداگانه بررسی شود.";
            bool polarized=profile?.Polarized==true||template.Definition.Value=="capacitor.electrolytic.generic";
            Polarity=value.Magnetic!=null?"هر سیم‌پیچ: پایهٔ نقطه‌دار و انتهای مستقل؛ علامت کوپل طبق جهت انتخاب‌شده":value.Junction?.Rgb!=null?(value.Junction.Rgb.CommonAnode?"چهار پایه: قرمز، آند مشترک، سبز، آبی":"چهار پایه: قرمز، کاتد مشترک، سبز، آبی"):value.Junction?.SymmetricBreakdown==true?"کلمپ متقارن؛ پایهٔ اول و دوم بدون قطبیت آند/کاتد":template.IsDiode?"پایهٔ اول آند، پایهٔ دوم کاتد":polarized?"پایهٔ اول مثبت، پایهٔ دوم منفی":"بدون قطبیت";
            ModelContract=value.Passive?.Tuning!=null?value.Passive.Tuning.Describe():value.Magnetic!=null?value.Magnetic.Describe():value.Junction!=null?value.Junction.Describe():template.IsDiode?"پیوند غیرخطی مستقیم به‌همراه مقاومت سری؛ شکست معکوس و بازیابی از نام خانواده استنتاج نمی‌شود.":"مدار معادل متمرکز؛ پارازیت‌ها، ذخیرهٔ انرژی و قوانین اختیاری از مقادیر همین مدل خوانده می‌شوند.";
            Identity(template,value);
            Geometry(template);
            Terminals(template);
            Primary(template,value);
            OpticalCollection(template,value);
            PhysicalWinding(template,value);
            PhysicalFilmRoll(template,value);
            PhysicalLayeredCapacitor(template,value);
            PhysicalOxideCapacitor(template,value);
            PhysicalDoubleLayerCapacitor(template,value);
            PhysicalConstructedInductor(template,value);
            if(value.Junction?.Rgb!=null) Rgb(value);
            else if(template.IsDiode) Junction(value,family);
            if(value.Junction?.Pin!=null)
            {
                var rows=new List<DiscretePropertyRow>();
                foreach(var p in value.Junction.Pin.Parameters)
                    rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Independent lumped PIN carrier coefficient; not manufacturer calibrated",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("حالت مستقل","بار حامل‌ها در لایهٔ ذاتی","C","در حل گذرا با تزریق، استخراج و بازترکیب تغییر می‌کند؛ از ولتاژ لحظه‌ای به‌تنهایی تعیین نمی‌شود.",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("رسانایی لایهٔ ذاتی","تابع بار حامل‌ها","S","پهنای مؤثر و مجموع تحرک‌ها در رسانایی واقعی مدل حضور دارند؛ مقاومت تماس جداست.",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("حد تقریب","جمعیت یکنواخت، میدان کم","",value.Junction.Pin.Describe(),DiscretePropertyState.Warning));
                rows.Add(new DiscretePropertyRow("دادهٔ سازنده","تأیید نشده","","زمان بازیابی، شکست، اشباع سرعت و مشخصهٔ فضایی از این مدل نتیجه گرفته نمی‌شود.",DiscretePropertyState.Warning));
                _sections.Add(new DiscretePropertySection("مدل حامل‌های دیود ‏PIN",rows));
            }
            else if(value.Junction?.Diffusion!=null)
            {
                var rows=new List<DiscretePropertyRow>();
                foreach(var p in value.Junction.Diffusion.Parameters)
                    rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Explicit PN injection-charge coefficient; no manufacturer calibration",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("جریان واقعی پایانه","هدایت + تغییر بار","A","بار تزریق‌شده در حل گذرا حضور دارد؛ حرکت نمایشی جای حل الکتریکی نیست.",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("مقاومت داخلی","صفر؛ مقاومت خارجی مجاز است","ohm","هر دو شاخهٔ هدایت و بار باید ولتاژ فیزیکی یکسان داشته باشند.",DiscretePropertyState.Warning));
                rows.Add(new DiscretePropertyRow("دامنهٔ معتبر","محدودهٔ مدل و زیر زانوی ادامهٔ عددی","V",value.Junction.Diffusion.Describe(),DiscretePropertyState.Warning));
                rows.Add(new DiscretePropertyRow("بازیابی معکوس","فقط استخراج بار مدل در مدار متصل","","مدل انتقال فضایی یا طول عمر مستقل حامل‌ها در دیود ‏PIN نیست؛ ضریب ‏TT زمان بازیابی تأییدشدهٔ سازنده نیست.",DiscretePropertyState.Warning));
                _sections.Add(new DiscretePropertySection("بار تزریق‌شدهٔ پیوند",rows));
            }
            else if(value.Junction?.Depletion!=null)
            {
                var rows=new List<DiscretePropertyRow>();
                foreach(var p in value.Junction.Depletion.Parameters)
                    rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Explicit educational depletion coefficient",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("حد اعتبار","بایاس معکوس تا صفر","V",value.Junction.Depletion.Describe(),DiscretePropertyState.Warning));
                _sections.Add(new DiscretePropertySection("ذخیرهٔ بار ناحیهٔ تهی",rows));
            }
            else if(value.Magnetic!=null) Magnetic(value);
            else Passive(value);
            if(value.Passive?.Tuning!=null) Mechanical(template,value);
            Ratings(template,value,family);
            if(SourceBound) Sources(value);
            Sections=new ReadOnlyCollection<DiscretePropertySection>(_sections);
        }
        private void Magnetic(PartValue value)
        {
            var model=value.Magnetic;
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Row("تعداد سیم‌پیچ",model.WindingCount.ToString(CultureInfo.InvariantCulture),"","هر سیم‌پیچ دو ترمینال مستقل دارد؛ پایهٔ برگشت مشترک ساخته نمی‌شود."));
            rows.Add(Row("اندوکتانس اولیه",N(value.Primary.Typ),"H","اندوکتانس خودی سیم‌پیچ اول، نه اندوکتانس مد مشترک کل پورت"));
            rows.Add(Row("ضریب کوپل",N(model.Coupling.Typ),"1","کمتر از یک؛ نشتی مثبت برای ماتریس انرژی مثبت"));
            rows.Add(Row("نسبت دور",N(model.TurnsRatio.Typ),"1","نسبت هر ثانویه به اولیه"));
            rows.Add(Row("مقاومت هر سیم‌پیچ",N(model.WindingResistance.Typ),"ohm","شاخهٔ مقاومتی صریح؛ توان آن جدا از انرژی هسته حساب می‌شود."));
            rows.Add(Row("جهت ثانویه",model.ReverseSecondary?"معکوس":"هم‌جهت","","علامت جمله‌های متقابل مطابق قرارداد نقطه است."));
            for(int i=0;i<model.WindingCount;i++)
                for(int j=0;j<model.WindingCount;j++)
                    rows.Add(Row("L["+(i+1)+","+(j+1)+"]",N(model.Inductance(value.Primary.Typ,i,j)),"H","ماتریس کامل متقارنِ اندوکتانس خودی و متقابل"));
            rows.Add(Row("انرژی میدان","مشترک میان سیم‌پیچ‌ها","J","برای محاسبهٔ انرژی، جریان همهٔ سیم‌پیچ‌ها لازم است؛ انرژی سلف‌های مستقل جایگزین آن نیست."));
            rows.Add(Missing("اشباع و پسماند","این مدل خطی و برگشت‌پذیر است؛ نام هسته قانون اشباع یا تلفات نمی‌سازد."));
            rows.Add(Missing("تلفات هسته","فقط مقاومت صریح مس مدل شده است؛ تلفات فرکانسی هسته موجود نیست."));
            rows.Add(Missing("عایق و ایمنی","جدایی گالوانیکی گراف، گواه ولتاژ عایقی یا ایمنی برق شهر نیست."));
            rows.Add(Missing("خازن بین سیم‌پیچ‌ها","مدل صریح فرکانس بالای سیم‌پیچ و تشدید انگلی موجود نیست."));
            Section("مجموعهٔ مغناطیسی چندسیم‌پیچه",rows);
        }
        private void Rgb(PartValue value)
        {
            var model=value.Junction.Rgb;
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Row("توپولوژی",model.CommonAnode?"آند مشترک":"کاتد مشترک","","سه پیوند مستقل، یک پایهٔ مشترک؛ بدون اتصال فرضی به زمین"));
            rows.Add(Row("ترتیب پایه‌ها","قرمز / مشترک / سبز / آبی","","ترتیب در گراف، ذخیره‌سازی و جای‌گذاری چهارسوراخه یکسان است.",DiscretePropertyState.Declared));
            rows.Add(Row("فاصلهٔ پایه‌های مجاور","2.54","mm","فاصلهٔ دو پایهٔ بیرونی ۷٫۶۲ میلی‌متر است.",DiscretePropertyState.Declared));
            rows.Add(Row("قرمز: جریان اشباع",N(value.Primary.Typ),"A","پارامتر اصلی این قطعه فقط مربوط به شاخهٔ قرمز است."));
            rows.Add(Row("قرمز: ضریب گسیل",N(value.Source.Typ),"","ضریب پیوند مستقیم"));
            rows.Add(Row("قرمز: مقاومت داخلی",N(value.SeriesResistance.Typ),"ohm","جایگزین مقاومت محدودکنندهٔ خارجی نیست."));
            foreach(var parameter in model.Parameters)
                rows.Add(Row(parameter.Name,N(parameter.Typ),parameter.Unit,"ضریب مستقل شاخهٔ سبز یا آبی؛ بدون کالیبراسیون سازنده"));
            rows.Add(Row("مسیر جریان","رنگ به مشترک یا برعکس، مطابق توپولوژی","","جریان هر شاخه از حل الکتریکی خودش خوانده می‌شود؛ ولتاژ به‌تنهایی چراغ را روشن نمی‌کند."));
            rows.Add(Missing("شار نوری و طیف","ضرایب الکتریکی، شار نوری، طول موج، نقطهٔ سفید یا پاسخ چشم را تعیین نمی‌کنند."));
            rows.Add(Missing("کوپل حرارتی","سه پیوند این مدل دمای ثابت دارند؛ گرم‌شدن مشترک بدنه مدل نشده است."));
            rows.Add(Missing("بازیابی و ذخیرهٔ بار","قانون مستقیمِ بدون حافظه به معنای مدل سوئیچینگ یا ظرفیت پیوند نیست."));
            rows.Add(Row("نمایش نور","نگاشت جریان هر رنگ","","مرجع نمایش ۲۰ میلی‌آمپر، حد ایمن یا مشخصهٔ سازنده نیست.",DiscretePropertyState.Warning));
            Section("مدل سه‌شاخهٔ چهاربایه",rows);
        }
        public static DiscretePartCard Create(PartTemplate template,PartValue value=null)
        {
            return new DiscretePartCard(template,value??template?.NewValue());
        }
        private void Section(string title,List<DiscretePropertyRow> rows)
        {
            _sections.Add(new DiscretePropertySection(title,rows));
        }
        private static DiscretePropertyRow Row(string name,string value,string unit,string note,DiscretePropertyState state=DiscretePropertyState.Modelled)
        {
            return new DiscretePropertyRow(name,value,unit,note,state);
        }
        private static DiscretePropertyRow Missing(string name,string note)
        {
            return Row(name,"تعریف نشده","",note,DiscretePropertyState.Unavailable);
        }
        private void Identity(PartTemplate template,PartValue value)
        {
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Row("خانواده",FamilyTitle,"","انتخاب خانواده به‌تنهایی تأییدکنندهٔ قطعهٔ تجاری نیست.",DiscretePropertyState.Declared));
            rows.Add(Row("شناسهٔ مدل",template.Definition.Value,"","شناسهٔ پایدار برای ذخیره و بارگذاری",DiscretePropertyState.Declared));
            rows.Add(Row("قطبیت",Polarity,"","ترتیب پایه‌ها در اتصال و گرافیک حفظ می‌شود.",DiscretePropertyState.Declared));
            if(SourceBound)
            {
                rows.Add(Row("سازنده",value.SourceDefinition.Manufacturer,"","اظهار واردکننده؛ احراز اصالت سازنده انجام نشده است.",DiscretePropertyState.Declared));
                rows.Add(Row("شمارهٔ دقیق",value.SourceDefinition.PartNumber,"","شمارهٔ تجاری به‌تنهایی ضرایب شبیه‌سازی را تعیین نمی‌کند.",DiscretePropertyState.Declared));
                rows.Add(Row("وضعیت ضرایب",Modified?"ویرایش‌شده":"مطابق استخراج اعلام‌شده","","مقایسهٔ عددی، نه تأیید صحت استخراج",Modified?DiscretePropertyState.Warning:DiscretePropertyState.Declared));
            }
            else rows.Add(Missing("شمارهٔ تجاری","هیچ شمارهٔ سازنده‌ای به این مقادیر آموزشی نسبت داده نشده است."));
            Section("هویت و اتصال",rows);
        }
        private void Terminals(PartTemplate template)
        {
            var rows=new List<DiscretePropertyRow>();
            foreach(var pin in template.Pins)
            {
                rows.Add(Row("پایهٔ "+pin.Number.ToString(CultureInfo.InvariantCulture),pin.Name,"",pin.Type.ToString(),DiscretePropertyState.Declared));
            }
            rows.Add(Row("تعداد ترمینال",template.Pins.Count.ToString(CultureInfo.InvariantCulture),"","توپولوژی چندسیم‌پیچه با ظاهر یک قطعهٔ دوپایه جایگزین نمی‌شود.",DiscretePropertyState.Declared));
            rows.Add(Row("نوع اتصال فیزیکی",template.Footprint.IsSmdCarrier?"قطعهٔ سطحی روی مبدل پایه‌دارِ صریح":(template.Pins.Count>2?"چندپایه؛ نیازمند همهٔ سوراخ‌ها و نوارهای مسی مستقل":"پایه‌دار؛ نیازمند جفت سوراخ سازگار"),"","قطعات سطحی به‌طور خودکار به قطعات پایه‌دار تبدیل نمی‌شوند.",DiscretePropertyState.Declared));
            Section("ترمینال‌های واقعی مدل",rows);
        }
        private void Geometry(PartTemplate template)
        {
            var f=template.Footprint;
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Row("پکیج",f.PackageId,"","هندسه از مدل الکتریکی مستقل است.",DiscretePropertyState.Declared));
            rows.Add(Row("شکل بدنه",f.Style.ToString(),"","مدل هندسی فعلی؛ نه نقشهٔ مکانیکی تلرانس‌دار",DiscretePropertyState.Declared));
            rows.Add(Row("طول بدنه",N(f.BodyLengthM*1000),"mm","بعد اسمی",DiscretePropertyState.Declared));
            rows.Add(Row("عرض بدنه",N(f.BodyWidthM*1000),"mm","بعد اسمی",DiscretePropertyState.Declared));
            rows.Add(Row("ارتفاع بدنه",N(f.BodyHeightM*1000),"mm","بعد اسمی",DiscretePropertyState.Declared));
            rows.Add(Row("فاصلهٔ پایه‌ها",N(f.PinPitchM*1000),"mm","جای‌گذاری باید با سوراخ‌های برد سازگار باشد؛ فاصله به‌دلخواه تغییر نمی‌کند.",DiscretePropertyState.Declared));
            rows.Add(Row("قطر پایه",N(f.LeadDiameterM*1000),"mm","قطر اسمی ترمینال مدل‌شده",DiscretePropertyState.Declared));
            Section("ابعاد فیزیکی",rows);
        }
        private void Primary(PartTemplate template,PartValue value)
        {
            var rows=new List<DiscretePropertyRow>();
            var p=value.Primary;
            string title=template.IsDiode?"جریان اشباع":template.Kind==ElementKind.Capacitor?"ظرفیت":template.Kind==ElementKind.Inductor?"اندوکتانس":"مقاومت";
            rows.Add(Row(title,N(p.Typ),p.Unit,value.Passive?.Tuning!=null?"مقدار محاسبه‌شده از هندسه و موقعیت ثابت؛ برابری کران‌ها به معنی تلرانس ساخت صفر نیست.":"مقدار اسمی مورد استفاده در مدل"));
            rows.Add(Row("کران پایین",N(p.Min),p.Unit,"کران پارامتر؛ نه حد مجاز کارکرد قطعه"));
            rows.Add(Row("کران بالا",N(p.Max),p.Unit,"کران پارامتر؛ نه حد مجاز کارکرد قطعه"));
            rows.Add(Row("نوع پشتوانه",p.Provenance.Source.ToString(),"",p.Provenance.Reference,DiscretePropertyState.Declared));
            if(!string.IsNullOrWhiteSpace(p.Provenance.PageOrFigure))
                rows.Add(Row("محل ارجاع",p.Provenance.PageOrFigure,"","صفحه یا شکل اعلام‌شدهٔ منبع",DiscretePropertyState.Declared));
            if(!string.IsNullOrWhiteSpace(p.Provenance.Revision))
                rows.Add(Row("بازنگری پشتوانه",p.Provenance.Revision,"","بازنگری ثبت‌شده؛ نه لزوماً آخرین نسخهٔ سازنده",DiscretePropertyState.Declared));
            if(p.Provenance.UncertaintyPct.HasValue)
                rows.Add(Row("عدم‌قطعیت اعلام‌شده",N(p.Provenance.UncertaintyPct.Value),"%","این عدد از سابقهٔ پارامتر خوانده شده و ادعای کالیبراسیون تازه نیست.",DiscretePropertyState.Declared));
            Section("مقدار و پشتوانه",rows);
        }
        private void Junction(PartValue value,DiscreteFamily family)
        {
            var rows=new List<DiscretePropertyRow>();
            if(value.Source!=null) rows.Add(Row("ضریب ایده‌آلی",N(value.Source.Typ),"","ضریب پیوند در رابطهٔ غیرخطی مستقیم"));
            else rows.Add(Missing("ضریب ایده‌آلی","در این مقدار ذخیره‌شده موجود نیست."));
            if(value.SeriesResistance!=null) rows.Add(Row("مقاومت سری",N(value.SeriesResistance.Typ),"ohm","افت مقاومتی مسیر مستقیم"));
            else rows.Add(Missing("مقاومت سری","مقدار صریح موجود نیست؛ قرارداد حل‌گر را بررسی کنید."));
            if(value.Junction==null)
                rows.Add(Missing("ولتاژ شکست معکوس","این مدل مستقیم، شکست زنر یا محدودسازی گذرا را پیاده نمی‌کند."));
            else
            {
                foreach(var parameter in value.Junction.Parameters)
                    rows.Add(Row(parameter.Name,N(parameter.Typ),parameter.Unit,value.Junction.Basis));
                rows.Add(Row("قانون هدایت توسعه‌یافته",value.Junction.HasBreakdown?"شکست نرم معکوس فعال":"بدون شکست معکوس","",value.Junction.Describe()));
            }
            rows.Add(Missing("زمان بازیابی معکوس","از نام دیود سریع یا شاتکی استنتاج نمی‌شود."));
            rows.Add(Missing("ظرفیت پیوندی","این مدل انتخاب‌شده شامل قانون ظرفیت پیوند نیست."));
            rows.Add(Missing("شارژ پیوند","انیمیشن جریان به معنای مدل ذخیرهٔ بار نیست."));
            if(family==DiscreteFamily.Led)
            {
                rows.Add(Row("نمایش نور","نگاشت نمایشی جریان","","نمایش نور بر پایهٔ نتیجهٔ پذیرفته‌شده است؛ خروجی نوری کالیبره نیست.",DiscretePropertyState.Declared));
                rows.Add(Missing("شار نوری و طول موج","رنگ ظاهری، گواه مشخصات نوری سازنده نیست."));
            }
            Section("رفتار پیوند",rows);
        }
        private void Passive(PartValue value)
        {
            var rows=new List<DiscretePropertyRow>();
            var m=value.Passive;
            if(m==null)
            {
                rows.Add(Missing("مدار معادل","پارامترهای پارازیتی صریح برای این مقدار ذخیره نشده‌اند."));
                Section("مدار معادل",rows); return;
            }
            rows.Add(Row("نوع مدل",m.Ideal?"ایده‌آل صریح":"مدار معادل غیرایده‌آل","",m.Technology));
            foreach(string key in PassiveModel.Keys)
            {
                var p=m[key];
                string label=key=="seriesR"?"مقاومت سری / تلفات سیم‌پیچ":key=="seriesL"?"اندوکتانس سری پایه":key=="parallelC"?"ظرفیت موازی":key=="parallelR"?"مقاومت نشتی / تلفات":key=="absorptionR"?"مقاومت جذب دی‌الکتریک":key=="absorptionC"?"ظرفیت جذب دی‌الکتریک":"ضریب دمایی مقاومت";
                rows.Add(Row(label,N(p.Typ),p.Unit,key=="parallelR"&&p.Typ==0?"صفر یعنی شاخه موجود نیست، نه اتصال کوتاه.":"ضریب صریح مدار معادل"));
            }
            rows.Add(Row("محل شاخهٔ نشتی",m.LeakageAcrossPrimary?"روی عنصر اصلی":"روی دو ترمینال خارجی","","تفاوت این دو توپولوژی در حل حفظ می‌شود."));
            rows.Add(Row("خودگرمایی",m.Thermal==null?"غیرفعال":"قانون صریح فعال","","بدون قانون حرارتی، دمای بدنه از رنگ یا ابعاد استنتاج نمی‌شود.",DiscretePropertyState.Declared));
            rows.Add(Row("وابستگی دمایی ذخیره",m.Temperature==null?"غیرفعال":"قانون صریح فعال","","قانون اختیاری دمایی خازن یا سلف",DiscretePropertyState.Declared));
            rows.Add(Row("ذخیرهٔ غیرخطی",m.NonlinearStorage==null?"غیرفعال":"قانون صریح فعال","","نام هسته یا دی‌الکتریک، قانون غیرخطی را خودکار فعال نمی‌کند.",DiscretePropertyState.Declared));
            if(m.Thermal!=null)
            {
                rows.Add(Row("مقاومت حرارتی",N(m.Thermal.Resistance.Typ),m.Thermal.Resistance.Unit,"ضریب صریح قانون خودگرمایی"));
                rows.Add(Row("ظرفیت حرارتی",N(m.Thermal.Capacity.Typ),m.Thermal.Capacity.Unit,"جرم حرارتی معادل؛ نه جرم مکانیکی بدنه"));
                rows.Add(Row("سقف مدل حرارتی",N(m.Thermal.MaximumCelsius.Typ),m.Thermal.MaximumCelsius.Unit,"مرز اعتبار قانون، نه پیش‌بینی سوختن قطعه"));
            }
            if(m.Temperature!=null)
            {
                rows.Add(Row("ضریب تغییر دمایی",N(m.Temperature.Coefficient.Typ),m.Temperature.Coefficient.Unit,"قانون خطی صریح مقدار اصلی"));
                rows.Add(Row("کمینهٔ دمای معتبر",N(m.Temperature.MinimumCelsius),"°C","مرز اعتبار اعلام‌شدهٔ قانون"));
                rows.Add(Row("بیشینهٔ دمای معتبر",N(m.Temperature.MaximumCelsius),"°C","مرز اعتبار اعلام‌شدهٔ قانون"));
            }
            if(m.NonlinearStorage!=null)
            {
                rows.Add(Row("زانوی ذخیرهٔ غیرخطی",N(m.NonlinearStorage.Knee.Typ),m.NonlinearStorage.Knee.Unit,"مقیاس قانون فعال؛ مستقل از نام فناوری"));
                rows.Add(Row("کسر باقیمانده",N(m.NonlinearStorage.ResidualFraction.Typ),m.NonlinearStorage.ResidualFraction.Unit,"ضریب صریح قانون ذخیره"));
                rows.Add(Row("حد حالت داخلی",N(m.NonlinearStorage.MaximumAbsoluteState.Typ),m.NonlinearStorage.MaximumAbsoluteState.Unit,"حد اعتبار مدل، نه حد مجاز سازنده"));
            }
            Section("مدار معادل و قوانین فعال",rows);
        }
        private void Ratings(PartTemplate template,PartValue value,DiscreteFamily family)
        {
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Missing("حد ولتاژ نامی","در این پروفایل عدد منبع‌دار مستقلی برای رتبه‌بندی ولتاژ ثبت نشده است."));
            rows.Add(Missing("حد جریان نامی","از اندازهٔ بدنه یا جریان نمایشی، جریان مجاز ساخته نمی‌شود."));
            rows.Add(Missing("محدودهٔ فرکانسی معتبر","حد عددی حل‌گر، تأیید پهنای‌باند فیزیکی قطعه نیست."));
            if(family==DiscreteFamily.Inductor)
            {
                rows.Add(Missing("جریان اشباع منبع‌دار","قانون غیرخطی اختیاری به‌تنهایی گواه جریان اشباع سازنده نیست."));
                rows.Add(Missing("ضریب کوپلینگ","این مدل دوپایه، سلف کوپل‌شدهٔ چندسیم‌پیچه نیست."));
                rows.Add(Missing("تعداد دور سازنده",value.Passive?.Tuning!=null?"تعداد دور تنظیم‌شده از هندسه خوانده می‌شود؛ تعداد دور تأییدشدهٔ سازنده نیست.":"دورهای ترسیمی جنبهٔ نمایشی دارند."));
                rows.Add(Missing("منحنی تلفات هسته","مقاومت تلفات ثابت جایگزین منحنی اندازه‌گیری‌شده نیست."));
            }
            if(family==DiscreteFamily.Capacitor)
            {
                rows.Add(Missing("ولتاژ شکست / عمر","خرابی، عمر و جهش نشتی معکوس از نام دی‌الکتریک محاسبه نمی‌شوند."));
                rows.Add(Missing("منحنی بایاس و فرکانس سازنده","قوانین اختیاری با ضرایب صریح فعال می‌شوند؛ از نام خانواده حدس زده نمی‌شوند."));
            }
            Section("حدود اعتبار و مشخصات ثبت‌نشده",rows);
        }
        private void Sources(PartValue value)
        {
            var source=value.SourceDefinition;
            var rows=new List<DiscretePropertyRow>();
            rows.Add(Row("سند الکتریکی",source.ElectricalUrl,"",source.ElectricalLocator,DiscretePropertyState.Declared));
            rows.Add(Row("هش سند الکتریکی",source.ElectricalSha256,"","هش اعلام‌شده؛ تطبیق بایت محلی جداست.",DiscretePropertyState.Declared));
            rows.Add(Row("سند مکانیکی",source.MechanicalUrl,"",source.MechanicalLocator,DiscretePropertyState.Declared));
            rows.Add(Row("هش سند مکانیکی",source.MechanicalSha256,"","نشانی سند به‌صورت خودکار باز نمی‌شود.",DiscretePropertyState.Declared));
            rows.Add(Row("شرایط",source.Conditions,"",source.Limitations,DiscretePropertyState.Warning));
            rows.Add(Row("بازنگری",source.Revision,"",source.Permission,DiscretePropertyState.Declared));
            Section("رسید منبع",rows);
        }
        private static string N(double value)
        {
            return value.ToString("G9",CultureInfo.InvariantCulture);
        }
    }
}
