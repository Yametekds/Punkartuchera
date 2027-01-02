using System.Globalization;
using Punkartuchera.Core.Maps;

namespace Punkartuchera.Core.Tests;

public class TerrainPresetTests
{
    private readonly DefaultTerrainCatalog _catalog = new();

    private static CustomTerrain Piece(string id, string name, TerrainShape shape = TerrainShape.Rectangle, int width = 15, int depth = 10, int height = 8, string material = "hormigon", int arm = 0) =>
        new() { Id = id, Name = name, Shape = shape, Width = width, Depth = depth, Height = height, MaterialId = material, Arm = arm };

    private static (TerrainLibrary Library, TerrainPreset Preset) LibraryWith(params (CustomTerrain Piece, int Count)[] pieces)
    {
        var library = new TerrainLibrary();
        var preset = new TerrainPreset { Id = "casa", Name = "Mi caja de casa" };
        foreach (var (piece, count) in pieces)
        {
            library.SavePiece(piece);
            preset.Entries.Add(new PresetEntry(piece.Id, count));
        }

        library.SavePreset(preset);
        return (library, preset);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(25, 3)]
    public void Cover_size_comes_from_the_height(int height, int size) =>
        Assert.Equal(size, TerrainType.SizeForHeight(height));

    [Fact]
    public void Custom_piece_takes_grade_from_material_and_abbreviation_from_name()
    {
        var type = Piece("pabcdef", "Ruina grande", TerrainShape.L, 20, 20, 8, arm: 5).ToType();

        Assert.Equal(3, type.Size);
        Assert.Equal("RG", type.Abbreviation);
        Assert.True(type.Custom);
        Assert.Equal(5, type.Arm);
    }

    [Theory]
    [InlineData(121, 10, 4, 0)]
    [InlineData(10, 0, 4, 0)]
    [InlineData(10, 10, 61, 0)]
    public void Piece_bigger_than_any_table_or_out_of_range_is_rejected(int width, int depth, int height, int arm) =>
        Assert.NotNull(Piece("pabcdef", "Torre", width: width, depth: depth, height: height, arm: arm).Problem());

    [Fact]
    public void L_piece_arms_must_be_thinner_than_the_footprint()
    {
        Assert.NotNull(Piece("pabcdef", "Esquina", TerrainShape.L, 10, 10, arm: 10).Problem());
        Assert.Null(Piece("pabcdef", "Esquina", TerrainShape.L, 10, 10, arm: 3).Problem());
    }

    [Fact]
    public void Removing_a_piece_takes_it_out_of_presets()
    {
        var (library, preset) = LibraryWith((Piece("pabcdef", "Torre"), 2), (Piece("pghjkmn", "Muro"), 1));

        library.RemovePiece("pabcdef");

        Assert.Single(library.Pieces);
        Assert.Equal(["pghjkmn"], preset.Entries.Select(e => e.TypeId));
    }

    [Fact]
    public void Built_in_presets_are_the_usual_scrap_and_volkus()
    {
        Assert.Equal(TerrainPreset.RulebookId, _catalog.Presets[0].Id);
        Assert.All(_catalog.Presets, p => Assert.True(p.BuiltIn));
        var volkus = _catalog.Presets.Single(p => p.Id == "volkus");
        Assert.Equal(11, volkus.Entries.Sum(e => e.Count));
        Assert.All(volkus.Entries, e => Assert.NotNull(_catalog.FindType(e.TypeId)));
        Assert.Contains(volkus.Entries, e => _catalog.FindType(e.TypeId)!.Shape == TerrainShape.L);
    }

    [Fact]
    public void Duplicate_is_an_editable_copy()
    {
        var copy = _catalog.Presets[1].Duplicate("nuevo");

        Assert.False(copy.BuiltIn);
        Assert.Equal("nuevo", copy.Id);
        Assert.EndsWith("(copia)", copy.Name, StringComparison.Ordinal);
        Assert.Equal(_catalog.Presets[1].Entries, copy.Entries);
    }

    [Fact]
    public void Rules_pick_for_usual_preset_matches_the_old_defaults()
    {
        foreach (var board in _catalog.Boards)
        {
            Assert.Equal(_catalog.DefaultCounts(board), PresetPicks.ForRules(_catalog.Presets[0], _catalog, board));
        }
    }

    [Fact]
    public void Rules_pick_takes_what_the_table_asks_per_size_in_pairs()
    {
        var (library, preset) = LibraryWith(
            (Piece("paaaaaa", "Casa", height: 10), 4),
            (Piece("pbbbbbb", "Torre", width: 8, depth: 8, height: 12), 4),
            (Piece("pcccccc", "Roca", height: 5), 10),
            (Piece("pdddddd", "Muro", height: 2), 10));
        var catalog = new ExtendedTerrainCatalog(_catalog, library.Pieces.Select(p => p.ToType()));
        var board = _catalog.FindBoard("90x90")!;

        var picks = PresetPicks.ForRules(preset, catalog, board);

        Assert.Equal(2, picks["paaaaaa"]);
        Assert.Equal(2, picks["pbbbbbb"]);
        Assert.Equal(6, picks["pcccccc"]);
        Assert.Equal(8, picks["pdddddd"]);
        Assert.Equal([0, 0, 0, 0], PresetPicks.Missing(preset, catalog, board));
    }

    [Fact]
    public void Short_preset_gives_what_it_has_and_reports_what_is_missing()
    {
        var volkus = _catalog.Presets.Single(p => p.Id == "volkus");
        var board = _catalog.FindBoard("90x90")!;

        var picks = PresetPicks.ForRules(volkus, _catalog, board);
        var missing = PresetPicks.Missing(volkus, _catalog, board);

        Assert.Equal(4, picks.Where(p => _catalog.FindType(p.Key)!.Size == 3).Sum(p => p.Value));
        Assert.Equal(2, picks["escombrospesados"]);
        Assert.Equal(3, picks["escombrosligeros"]);
        Assert.Equal(4, missing[2]);
        Assert.Equal(5, missing[1]);
        Assert.Equal(0, missing[3]);
    }

    [Fact]
    public void Everything_puts_all_the_preset_on_the_table()
    {
        var volkus = _catalog.Presets.Single(p => p.Id == "volkus");

        Assert.Equal(11, PresetPicks.Everything(volkus).Values.Sum());
    }

    [Fact]
    public void Packed_preset_round_trips_without_photo_or_note()
    {
        var tower = Piece("pabcdef", "Torre de vigía", width: 12, depth: 12, height: 20, material: "chapagruesa");
        tower.PhotoKey = "foto";
        tower.Note = "La de la tapa rota";
        var corner = Piece("pghjkmn", "Esquina", TerrainShape.L, 18, 14, 9, "ladrillo", arm: 4);
        var (library, preset) = LibraryWith((tower, 2), (corner, 3));
        preset.Entries.Add(new PresetEntry("barricada", 4));

        var text = TerrainPresetCodec.Encode(preset, library.FindPiece);
        var decoded = TerrainPresetCodec.Decode(text, _catalog)!;

        Assert.DoesNotContain('+', text);
        Assert.DoesNotContain('/', text);
        Assert.DoesNotContain('=', text);
        Assert.Equal("Mi caja de casa", decoded.Preset.Name);
        Assert.Equal(preset.Entries, decoded.Preset.Entries);
        Assert.Equal(2, decoded.Pieces.Count);
        var back = decoded.Pieces.Single(p => p.Id == "pghjkmn");
        Assert.True(back.SameShapeAs(corner));
        Assert.Null(decoded.Pieces.Single(p => p.Id == "pabcdef").PhotoKey);
        Assert.Null(decoded.Pieces.Single(p => p.Id == "pabcdef").Note);
        Assert.Equal(
            TerrainPresetCodec.Fingerprint(preset, library.FindPiece),
            TerrainPresetCodec.Fingerprint(decoded.Preset, id => decoded.Pieces.FirstOrDefault(p => p.Id == id)));
    }

    [Fact]
    public void Six_own_pieces_fit_in_a_short_text()
    {
        var pieces = Enumerable.Range(0, 6)
            .Select(i => (Piece($"pabcde{"fghjkm"[i]}", $"Pieza {i}", width: 10 + i, height: 3 + i), 2))
            .ToArray();
        var (library, preset) = LibraryWith(pieces);

        Assert.InRange(TerrainPresetCodec.Encode(preset, library.FindPiece).Length, 50, 260);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es base64 !!")]
    [InlineData("AQ")]
    [InlineData("_____w")]
    public void Garbage_is_not_a_preset(string text) =>
        Assert.Null(TerrainPresetCodec.Decode(text, _catalog));

    [Fact]
    public void Decoding_clamps_unknown_pieces_and_sizes()
    {
        var huge = Piece("pabcdef", new string('x', 80), width: 200, depth: 200, height: 200);
        var (library, preset) = LibraryWith((huge, 9));
        preset.Entries.Add(new PresetEntry("nosequees", 2));

        var decoded = TerrainPresetCodec.Decode(TerrainPresetCodec.Encode(preset, library.FindPiece), _catalog)!;

        var piece = Assert.Single(decoded.Pieces);
        Assert.Equal(CustomTerrain.MaxSide, piece.Width);
        Assert.Equal(CustomTerrain.MaxHeight, piece.Height);
        Assert.True(piece.Name.Length <= CustomTerrain.MaxNameLength);
        Assert.Equal(["pabcdef"], decoded.Preset.Entries.Select(e => e.TypeId));
    }

    [Fact]
    public void Fingerprint_is_two_dictable_letters_and_changes_with_the_preset()
    {
        var (library, preset) = LibraryWith((Piece("pabcdef", "Torre"), 2));
        var first = TerrainPresetCodec.Fingerprint(preset, library.FindPiece);

        preset.Entries[0] = preset.Entries[0] with { Count = 3 };
        var second = TerrainPresetCodec.Fingerprint(preset, library.FindPiece);

        Assert.Equal(2, first.Length);
        Assert.All(first, c => Assert.Contains(c, MapSeed.Alphabet));
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("K7Q2XM-P4", "K7Q2XM", "P4")]
    [InlineData("k7q2xm p4", "K7Q2XM", "P4")]
    [InlineData("K7Q2XMP4", "K7Q2XM", "P4")]
    [InlineData("K7Q2XM", "K7Q2XM", null)]
    public void Typed_code_splits_into_map_and_preset(string text, string code, string? print)
    {
        var split = MapTerrain.SplitCode(text);

        Assert.Equal((code, print), split);
    }

    [Theory]
    [InlineData("https://punkartuchera.com/mapa?codigo=K7Q2XM&preset=P4&chatarra=AQ", "mapa?codigo=K7Q2XM&preset=P4&chatarra=AQ")]
    [InlineData("mapa?chatarra=AQ", "mapa?chatarra=AQ")]
    [InlineData("https://punkartuchera.com/bandas/1", null)]
    [InlineData("https://otra.web/mapa?foo=1", null)]
    [InlineData("PKB1:BANDA", null)]
    public void Map_link_is_found_in_a_scanned_text(string text, string? link) =>
        Assert.Equal(link, MapTerrain.MapLink(text));

    [Fact]
    public void Payload_comes_from_a_link_or_a_bare_text()
    {
        Assert.Equal("AQab", MapTerrain.PayloadFrom("https://punkartuchera.com/mapa?preset=P4&chatarra=AQab"));
        Assert.Equal("AQab", MapTerrain.PayloadFrom("  AQab\n"));
    }

    [Fact]
    public void Resolve_finds_saved_preset_by_its_letters()
    {
        var (library, preset) = LibraryWith((Piece("pabcdef", "Torre"), 2));
        var print = TerrainPresetCodec.Fingerprint(preset, library.FindPiece);

        var terrain = MapTerrain.Resolve(_catalog, library, print, null);

        Assert.Same(preset, terrain.Preset);
        Assert.Null(terrain.Shared);
        Assert.False(terrain.Unknown);
        Assert.Equal($"K7Q2XM-{print}", terrain.ShortCode("K7Q2XM"));
        Assert.NotNull(terrain.Payload);
        Assert.NotNull(terrain.Catalog.FindType("pabcdef"));
    }

    [Fact]
    public void Resolve_uses_the_link_preset_when_it_is_not_saved()
    {
        var (library, preset) = LibraryWith((Piece("pabcdef", "Torre"), 2));
        var payload = TerrainPresetCodec.Encode(preset, library.FindPiece);
        var print = TerrainPresetCodec.Fingerprint(preset, library.FindPiece);

        var terrain = MapTerrain.Resolve(_catalog, new TerrainLibrary(), print, payload);

        Assert.NotNull(terrain.Shared);
        Assert.Equal(print, terrain.Fingerprint);
        Assert.Equal("Torre", terrain.Catalog.FindType("pabcdef")!.Name);
    }

    [Fact]
    public void Resolve_flags_a_code_whose_preset_is_missing()
    {
        var terrain = MapTerrain.Resolve(_catalog, new TerrainLibrary(), "ZZ", null);

        Assert.True(terrain.Unknown);
        Assert.Equal(TerrainPreset.RulebookId, terrain.Preset.Id);
    }

    [Fact]
    public void Built_in_volkus_is_found_by_its_letters_without_payload()
    {
        var volkus = _catalog.Presets.Single(p => p.Id == "volkus");
        var terrain = MapTerrain.For(volkus, _catalog, new TerrainLibrary());

        var again = MapTerrain.Resolve(_catalog, new TerrainLibrary(), terrain.Fingerprint, null);

        Assert.Null(terrain.Payload);
        Assert.Same(volkus, again.Preset);
    }

    [Fact]
    public void Usual_preset_keeps_the_plain_code()
    {
        var terrain = MapTerrain.Resolve(_catalog, new TerrainLibrary(), null, null);

        Assert.Equal("K7Q2XM", terrain.ShortCode("K7Q2XM"));
        Assert.Null(terrain.Payload);
    }

    [Fact]
    public void Adopting_a_shared_preset_reuses_equal_pieces_and_renames_clashes()
    {
        var (theirs, preset) = LibraryWith((Piece("pabcdef", "Torre"), 2), (Piece("pghjkmn", "Muro", height: 2), 3));
        var shared = TerrainPresetCodec.Decode(TerrainPresetCodec.Encode(preset, theirs.FindPiece), _catalog)!;
        var mine = new TerrainLibrary();
        mine.SavePiece(Piece("pabcdef", "Torre"));
        mine.SavePiece(Piece("pghjkmn", "Otra cosa"));

        var saved = mine.Adopt(shared);

        Assert.Equal(3, mine.Pieces.Count);
        Assert.Contains(saved.Entries, e => e.TypeId == "pabcdef");
        var renamed = saved.Entries.Single(e => e.TypeId != "pabcdef").TypeId;
        Assert.NotEqual("pghjkmn", renamed);
        Assert.Equal("Muro", mine.FindPiece(renamed)!.Name);
    }

    [Fact]
    public void Tidy_drops_bad_pieces_and_unknown_entries()
    {
        var library = new TerrainLibrary
        {
            Pieces = [Piece("malo", "Sin id bueno"), Piece("pabcdef", "Torre", width: 500)],
            Presets = [new TerrainPreset { Id = "x", Name = "", Entries = [new("pabcdef", 99), new("malo", 1), new("ruina", 2)] }],
        };

        library.Tidy(_catalog);

        var piece = Assert.Single(library.Pieces);
        Assert.Equal(CustomTerrain.MaxSide, piece.Width);
        var preset = Assert.Single(library.Presets);
        Assert.Equal([new PresetEntry("pabcdef", TerrainPreset.MaxCount), new PresetEntry("ruina", 2)], preset.Entries);
        Assert.False(string.IsNullOrWhiteSpace(preset.Name));
    }

    [Fact]
    public void L_pieces_are_placed_with_their_twin_turned_half_a_circle()
    {
        var volkus = _catalog.Presets.Single(p => p.Id == "volkus");
        var counts = PresetPicks.Everything(volkus)
            .Select(p => new TerrainCount(_catalog.FindType(p.Key)!, p.Value, _catalog.FindMaterial(_catalog.FindType(p.Key)!.MaterialId)!))
            .ToList();

        foreach (var orientation in new[] { DeploymentOrientation.Horizontal, DeploymentOrientation.Vertical })
        {
            var layout = MapGenerator.Generate(_catalog.DefaultBoard, counts, "K7Q2XM", orientation);
            var ls = layout.Pieces.Where(p => p.Type.Shape == TerrainShape.L).ToList();

            Assert.Equal(4, ls.Count);
            foreach (var piece in ls)
            {
                var twin = ls.Single(o => Math.Abs(o.X - (layout.Board.Width - piece.X)) < 0.01 && Math.Abs(o.Y - (layout.Board.Height - piece.Y)) < 0.01);
                Assert.Equal((piece.Corner + 2) % 4, twin.Corner);
            }
        }
    }

    [Fact]
    public void Maps_without_l_pieces_are_the_same_as_before()
    {
        var counts = TerrainSelection.ToCounts(TerrainSelection.Defaults(_catalog, _catalog.DefaultBoard), _catalog);

        var layout = MapGenerator.Generate(_catalog.DefaultBoard, counts, "K7Q2XM");

        var text = string.Join(';', layout.Pieces.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Type.Id}@{p.X:0.#},{p.Y:0.#}")));
        Assert.Equal(LegacyDefaultMap, text);
    }

    private const string LegacyDefaultMap =
        "bidones@20,8;barricada@40,8;chabola@77,15;chatarra@101,16;barricada@8,23;fabrica@37,26;maleza@67,33;ruina@95,43;coche@13,49;rocas@60,49;chatarra@32,50;bidones@77,54;bidones@43,66;chatarra@88,70;rocas@60,71;coche@107,71;ruina@25,77;maleza@53,87;fabrica@83,94;barricada@112,97;chatarra@19,104;chabola@43,105;barricada@80,112;bidones@100,112";
}
