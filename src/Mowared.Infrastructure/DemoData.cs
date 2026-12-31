using Mowared.Domain;

namespace Mowared.Infrastructure;

/// <summary>Invented suppliers, prices and history for local use. Built with the real domain rules.</summary>
internal static class DemoData
{
    public static void AddTo(MowaredDbContext db, Contractor contractor, User engineer, User officer, User manager, DateTimeOffset now)
    {
        var id = contractor.Id;
        var tower = new Site(id, "برج النيل - Nile Tower", "Assiut, Corniche");
        var rebar = new Material(id, "rebar-16", "حديد تسليح 16 مم", "Steel rebar 16mm", Unit.Tonne);
        var cement = new Material(id, "cement-42", "أسمنت بورتلاندي 42.5", "Portland cement 42.5", Unit.Tonne);
        var bricks = new Material(id, "brick-red", "طوب أحمر", "Red bricks", Unit.ThousandPieces);
        var concrete = new Material(id, "concrete-300", "خرسانة جاهزة 300", "Ready-mix concrete 300", Unit.CubicMetre);
        db.AddRange(tower, new Site(id, "كمبوند الواحة - Oasis Compound", "New Assiut"), rebar, cement, bricks, concrete);

        Supplier Sells(string name, string contact, params Material[] materials)
        {
            var supplier = new Supplier(id, name, contact);
            db.Add(supplier);
            db.AddRange(materials.Select(m => new SupplierMaterial(supplier, m)));
            return supplier;
        }

        var ahram = Sells("الأهرام للحديد - Ahram Steel", "ahram@supplier.test", rebar);
        var saeed = Sells("الصعيد للتوريدات - Saeed Supplies", "saeed@supplier.test", rebar, cement);
        var delta = Sells("دلتا ستيل - Delta Steel", "delta@supplier.test", rebar);
        var masr = Sells("مصر للأسمنت - Masr Cement", "masr@supplier.test", cement, concrete);
        var nour = Sells("النور لمواد البناء - Nour Materials", "nour@supplier.test", rebar, bricks, cement);

        // Past orders give each supplier a delivery record.
        void History(Supplier supplier, Material material, int onTime, int late, int price)
        {
            for (var i = 0; i < onTime + late; i++)
            {
                var day = now.AddDays(-20 - 12 * i - price / 100 % 5);
                var promised = CairoTime.Today(day).AddDays(5);
                var request = new MaterialRequest(engineer, tower, material, 10, material.DefaultUnit, promised, day);
                var rfq = new Rfq(request, supplier, 1, day);
                var quote = new Quote(rfq, new QuoteTerms(price - 250 * i + 170 * (i * 7 % 3), "EGP", material.DefaultUnit, false, 10,
                    material.DefaultUnit, 5_000, promised, day.AddDays(3), "Cash on delivery"), day);
                var draft = new PurchaseDraft(contractor, request, quote, day);
                var decision = new Decision(draft, manager, DecisionKind.Approved, null, day);
                var order = new PurchaseOrder(decision, day);
                var arrived = promised.AddDays(i < late ? 4 : 0);
                db.AddRange(request, rfq, quote, draft, decision, order,
                    new Delivery(order, officer, arrived, day.AddDays(10)));
            }
        }
        History(ahram, rebar, onTime: 2, late: 4, price: 37_900);
        History(saeed, rebar, onTime: 7, late: 1, price: 38_300);
        History(delta, rebar, onTime: 4, late: 1, price: 38_700);

        // One open purchase, ready to compare.
        var needed = CairoTime.Today(now).AddDays(12);
        var open = new MaterialRequest(engineer, tower, rebar, 40, Unit.Tonne, needed, now);
        db.Add(open);
        void Quoted(Supplier supplier, QuoteTerms? terms)
        {
            var rfq = new Rfq(open, supplier, 1, now);
            db.Add(rfq);
            if (terms is not null) db.Add(new Quote(rfq, terms, now));
        }
        Quoted(ahram, new(38_000, "EGP", Unit.Tonne, false, 40, Unit.Tonne, 20_000, needed.AddDays(2), now.AddDays(4), "50% advance"));
        Quoted(saeed, new(42.5m, "EGP", Unit.Kilogram, true, 40, Unit.Tonne, 0, needed.AddDays(-2), now.AddDays(5), "Cash on delivery"));
        Quoted(delta, new(37_900, "EGP", Unit.Tonne, null, 60, Unit.Tonne, null, needed, now.AddDays(3), "Cash on delivery"));
        Quoted(nour, null);
    }
}
