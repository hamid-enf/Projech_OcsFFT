using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void Mechanical(PartTemplate template,PartValue value)
        {
            var model=value.Passive.Tuning;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePackage(template.Footprint); model.ValidatePrimary(value.Primary);
            var rows=new List<DiscretePropertyRow>();
            bool capacitor=model.Law==MechanicalTuningKind.AnnularSectorCapacitor;
            rows.Add(Row("قانون تنظیم",capacitor?"هم‌پوشانی قطاع حلقوی":"رلوکتانس سری با مغزی قابل ورود","","تقریب هندسی صریح؛ نه منحنی تنظیم کالیبره‌شدهٔ سازنده"));
            rows.Add(Row("موقعیت ثابت",N(model.Position),"1","صفر تا یک؛ اعمال موقعیت جدید، اجرای الکتریکی را بازنشانی می‌کند."));
            if(capacitor)
            {
                rows.Add(Row("زاویهٔ روتور",N(model.RotorAngleRadians*180/Math.PI),"deg","فقط روتور می‌چرخد؛ استاتور و فاصلهٔ پایه‌ها ثابت‌اند."));
                rows.Add(Row("کسر هم‌پوشانی",N(1-model.Position),"1","هم‌پوشانی صفر فقط ظرفیت بخش فعال را حذف می‌کند؛ ظرفیت سرگردان مثبت باقی می‌ماند."));
                rows.Add(Row("تعداد الکترود",N(model["activeGaps"].Typ+1),"1","تعداد واقعی لایه‌های هندسه، یک عدد بیشتر از شکاف‌های فعال است."));
                rows.Add(Row("شکاف سطحی",N(model["plateGap"].Typ*1e6),"μm","فاصلهٔ سطح دو فلز؛ ضخامت فلز جداگانه در جاگیری هندسی حضور دارد."));
            }
            else
            {
                rows.Add(Row("عمق ورود مغزی",N(model.InsertionMetres*1000),"mm","مغزی و محور در محدودهٔ بدنه جابه‌جا می‌شوند؛ پایهٔ سوم ساخته نمی‌شود."));
                rows.Add(Row("تعداد دور تنظیم‌شده",N(model["turns"].Typ),"1","تعداد کامل دورهای هندسه؛ نه تعداد دور استخراج‌شده از شمارهٔ تجاری"));
                rows.Add(Row("طول کل رسانا",N(model.TotalConductorLengthMetres()),"m","طول مارپیچ و طول اضافی صریح اتصالات؛ نه قطر بیرونی عایق به‌جای سطح فلز"));
                rows.Add(Row("سطح فلز رسانا",N(model.ConductorAreaSquareMetres()),"m2","از قطر فلز بدون عایق محاسبه می‌شود."));
                rows.Add(Row("مقاومت سیم‌پیچ",N(model.WindingResistance().Typ),"ohm","مقاومت مستقیم مرجع در ۲۵ درجه؛ از طول، سطح فلز و مقاومت ویژه محاسبه می‌شود."));
                rows.Add(Row("کمینهٔ اتصال داخلی",N(model.MinimumInternalLeadLength(template.Footprint)*1000),"mm","طول اضافی سیم نمی‌تواند از مسیر ترسیمی تا خروجی‌های بدنه کوتاه‌تر باشد."));
            }
            foreach(var parameter in model.Parameters)
                rows.Add(Row("\u200f"+parameter.Name,N(parameter.Typ),parameter.Unit,"ورودی صریح هندسه یا ماده؛ مقدار قطعی تنظیم‌شده، گواه نبود عدم‌قطعیت ساخت نیست.",DiscretePropertyState.Declared));
            rows.Add(Row("مقدار اصلی حل‌گر",N(value.Primary.Typ),value.Primary.Unit,"هندسه این مقدار را تعیین می‌کند؛ ضریب دمایی و ذخیرهٔ غیرخطی، در صورت فعال بودن، جدا اعمال می‌شوند."));
            rows.Add(Row("نصب فیزیکی","دو ترمینال، بدون تغییر جای پایه‌ها","","هندسهٔ داخلی تنظیم می‌شود؛ اتصال مسی برد و مسیر سیم‌ها جابه‌جا نمی‌شود.",DiscretePropertyState.Declared));
            rows.Add(Missing("دینامیک مکانیکی","چرخش پیوسته، اینرسی، اصطکاک و توان محرک حل نمی‌شوند؛ این مدل فقط موقعیت ثابت دارد."));
            rows.Add(Missing("کار مکانیکیِ گذرا","نیرو یا گشتاور شرطی از هم‌انرژی، تاریخچهٔ حرکت یا کار مکانیکی پذیرفته‌شده نیست."));
            rows.Add(Missing("تأیید سازنده","هندسه، ماده، تلرانس و منحنی تنظیم با شمارهٔ تجاری سازنده تطبیق داده نشده‌اند."));
            Section("تنظیم مکانیکی و اتصال آن به فیزیک الکتریکی",rows);
        }
    }
}
