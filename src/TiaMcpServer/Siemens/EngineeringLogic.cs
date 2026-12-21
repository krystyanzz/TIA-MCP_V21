using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TiaMcpServer.Siemens
{
    internal static class EngineeringLogic
    {
        internal static string Scaling(EngineeringRow r)
        {
            string name = r.Identifier(0);
            var numbers = Enumerable.Range(1, 4).Select(i => (float)r.Number(i)).ToArray();
            if (numbers[0] >= numbers[1] || numbers[2] == numbers[3] ||
                string.IsNullOrWhiteSpace(r[5]) || (r[6] != "Sim" && r[6] != "Nao"))
                throw r.Error("Check ranges, engineering unit and saturation (Sim/Nao).");
            string Real(int i) => "REAL#" + numbers[i].ToString("R", CultureInfo.InvariantCulture);
            string clamp = r[6] == "Sim" ? "        #Fraction := LIMIT(MN := 0.0, IN := #Fraction, MX := 1.0);" : "";
            return $@"FUNCTION ""{name}"" : Void
VERSION : 0.1
VAR_INPUT
    RawInput : Real;
    UseCustomRange : Bool;
    CustomRawLow : Real;
    CustomRawHigh : Real;
    CustomEngLow : Real;
    CustomEngHigh : Real;
END_VAR
VAR_OUTPUT
    ScaledValue : Real;
    BadRange : Bool;
    OutsideRange : Bool;
END_VAR
VAR_TEMP
    RawLow : Real;
    RawHigh : Real;
    EngLow : Real;
    EngHigh : Real;
    Fraction : Real;
END_VAR
BEGIN
    IF #UseCustomRange THEN
        #RawLow := #CustomRawLow;
        #RawHigh := #CustomRawHigh;
        #EngLow := #CustomEngLow;
        #EngHigh := #CustomEngHigh;
    ELSE
        #RawLow := {Real(0)};
        #RawHigh := {Real(1)};
        #EngLow := {Real(2)};
        #EngHigh := {Real(3)};
    END_IF;
    #BadRange := (#RawHigh <= #RawLow) OR (#EngHigh = #EngLow);
    #OutsideRange := (#RawInput < #RawLow) OR (#RawInput > #RawHigh);
    IF #BadRange THEN
        #ScaledValue := 0.0;
    ELSE
        #Fraction := (#RawInput - #RawLow) / (#RawHigh - #RawLow);
{clamp}
        #ScaledValue := #EngLow + (#Fraction * (#EngHigh - #EngLow));
    END_IF;
END_FUNCTION";
        }

        internal static string Motor(EngineeringRow r)
        {
            string name = r.Identifier(0);
            uint timeout = r.Integer(2, 3600000);
            if (r[1] != "Motor" && r[1] != "Bomba")
                throw r.Error("Only direct starters (Motor/Bomba) are supported.");
            // A non-retentive lab model. Callers supply elapsed milliseconds per scan.
            return $@"FUNCTION_BLOCK ""{name}""
VERSION : 0.1
VAR_INPUT
    StartRequest : Bool;
    StopRequest : Bool;
    Permitted : Bool;
    RunFeedback : Bool;
    ResetRequest : Bool;
    CycleMs : DInt;
END_VAR
VAR_OUTPUT
    RunDemand : Bool;
    TripActive : Bool;
END_VAR
VAR
    DemandMemory : Bool;
    TripMemory : Bool;
    StartArmed : Bool;
    ElapsedMs : DInt;
END_VAR
BEGIN
    IF #StopRequest OR NOT #Permitted OR #ResetRequest OR (#CycleMs <= 0) THEN
        #DemandMemory := FALSE;
        #StartArmed := FALSE;
        #ElapsedMs := 0;
        IF #ResetRequest AND NOT #StartRequest AND NOT #RunFeedback THEN
            #TripMemory := FALSE;
        END_IF;
    ELSIF #TripMemory THEN
        #DemandMemory := FALSE;
        #StartArmed := FALSE;
    ELSE
        IF NOT #StartRequest THEN
            #StartArmed := TRUE;
        ELSIF #StartArmed AND NOT #RunFeedback THEN
            #DemandMemory := TRUE;
            #StartArmed := FALSE;
        ELSE
            #StartArmed := FALSE;
        END_IF;
        IF #DemandMemory AND NOT #RunFeedback THEN
            IF #CycleMs >= ({timeout} - #ElapsedMs) THEN
                #TripMemory := TRUE;
                #DemandMemory := FALSE;
                #StartArmed := FALSE;
                #ElapsedMs := 0;
            ELSE
                #ElapsedMs := #ElapsedMs + #CycleMs;
            END_IF;
        ELSE
            #ElapsedMs := 0;
        END_IF;
    END_IF;
    #RunDemand := #DemandMemory;
    #TripActive := #TripMemory;
END_FUNCTION_BLOCK";
        }

        internal static string Matrix(EngineeringRow[] rows, List<object> truth)
        {
            var name = rows[0].Identifier(0);
            var inputs = rows.Select(r => r.Identifier(1)).Distinct().ToArray();
            var outputs = rows.Select(r => r.Identifier(2)).Distinct().ToArray();
            if (inputs.Length > 10 || outputs.Length > 64 ||
                inputs.Concat(outputs).Append(name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Length + outputs.Length + 1)
                throw rows[0].Error("Ambiguous identifiers or matrix larger than 10 inputs / 64 outputs.");
            var pairs = new HashSet<(string, string)>();
            foreach (var row in rows)
            {
                if (!pairs.Add((row[1], row[2])) || row[3] != "1")
                    throw row.Error("Duplicate pair or conflicting action. Only active-high OR actions are allowed.");
            }
            var map = outputs.ToDictionary(o => o, o => rows.Where(r => r[2] == o).ToArray());
            for (int bits = 0; bits < 1 << inputs.Length; bits++)
            {
                var causes = inputs.Where((_, i) => (bits & (1 << i)) != 0).ToArray();
                var active = rows.Where(r => causes.Contains(r[1])).ToArray();
                truth.Add(new { block = name, causes, effects = active.Select(r => r[2]).Distinct().ToArray(),
                    sourceRows = active.Select(r => r.Row).ToArray() });
            }
            var s = new StringBuilder($"FUNCTION \"{name}\" : Void\nVERSION : 0.1\nVAR_INPUT\n");
            foreach (var input in inputs) s.AppendLine($"    {input} : Bool;");
            s.AppendLine("END_VAR\nVAR_OUTPUT");
            foreach (var output in outputs) s.AppendLine($"    {output} : Bool;");
            s.AppendLine("END_VAR\nBEGIN");
            foreach (var output in outputs)
            {
                s.AppendLine("    // Matriz " + string.Join(", ", map[output].Select(r => r.Row)));
                s.AppendLine($"    #{output} := " + string.Join(" OR ", map[output].Select(r => "#" + r[1])) + ";");
            }
            return s.AppendLine("END_FUNCTION").ToString();
        }
    }
}
