using System.Linq;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Validation;

namespace TiaMcpServer.Test
{
    [TestClass]
    public sealed class TestUnifiedScreenPlanning
    {
        private readonly UnifiedScreenPlanValidator validator = new UnifiedScreenPlanValidator();

        [TestMethod] public void SafeMode_IsRequired() { var result = validator.Validate(ValidPlan(safeMode: false)); Assert.IsTrue(result.Errors.Any(e => e.Code == "SAFE_MODE_REQUIRED")); }
        [TestMethod] public void WorkingCopy_CannotEqualOriginal() { var plan = ValidPlan(); var result = validator.Validate(plan, plan.WorkingProjectPath); Assert.IsTrue(result.Errors.Any(e => e.Code == "ORIGINAL_PROJECT_PROTECTED")); }
        [TestMethod] public void DuplicateNames_AreRejected() { var plan = ValidPlan(); plan.Items.Add(Item("A", 0)); plan.Items.Add(Item("A", 20)); Assert.IsTrue(validator.Validate(plan).Errors.Any(e => e.Code == "DUPLICATE_ITEM")); }
        [TestMethod] public void OutOfBounds_IsRejected() { var plan = ValidPlan(); plan.Items.Add(Item("A", 95)); Assert.IsTrue(validator.Validate(plan).Errors.Any(e => e.Code == "OUT_OF_BOUNDS")); }
        [TestMethod] public void InvalidDimensions_AreRejected() { var plan = ValidPlan(); plan.Width = 0; Assert.IsTrue(validator.Validate(plan).Errors.Any(e => e.Code == "INVALID_DIMENSIONS")); }
        [TestMethod] public void DuplicateBindings_AreRejected() { var plan = ValidPlan(); var item = Item("FP", 0); item.Type = UnifiedScreenItemType.Faceplate; item.FaceplateType = "FP_Motor"; item.Bindings.Add(new UnifiedTagBinding { InterfaceMember = "Motor", Tag = "A" }); item.Bindings.Add(new UnifiedTagBinding { InterfaceMember = "Motor", Tag = "B" }); plan.Items.Add(item); Assert.IsTrue(validator.Validate(plan).Errors.Any(e => e.Code == "DUPLICATE_BINDING")); }
        [TestMethod] public void UnsafeReferenceObject_IsNeverReusable() { Assert.AreEqual(ReferenceObjectClassification.DoNotCopy, validator.ClassifyReferenceObject("Background", true, false, false, false)); }
        [TestMethod] public void StaticBackground_CanBeClassifiedReusable() { Assert.AreEqual(ReferenceObjectClassification.ReusableStatic, validator.ClassifyReferenceObject("BackgroundRectangle", false, false, false, false)); }
        [TestMethod] public void ValidPlan_PassesPureValidation() { Assert.IsTrue(validator.Validate(ValidPlan()).IsValid); }

        private static UnifiedScreenPlan ValidPlan(bool safeMode = true) => new UnifiedScreenPlan { SafeMode = safeMode, WorkingProjectPath = @"C:\work\Copy", HmiDeviceName = "Unified", ReferenceScreenName = "Reference", NewScreenName = "AI_TEST_SCREEN_001", Width = 100, Height = 100 };
        private static UnifiedScreenItemPlan Item(string name, double x) => new UnifiedScreenItemPlan { Type = UnifiedScreenItemType.Rectangle, Name = name, X = x, Y = 0, Width = 10, Height = 10 };
    }
}
