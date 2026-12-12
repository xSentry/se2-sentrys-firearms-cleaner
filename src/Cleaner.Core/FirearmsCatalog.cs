namespace SentrysFirearms.Cleaner;

internal static class FirearmsCatalog
{
    internal static readonly Guid Project = new("27177635-4a61-4158-b3a7-e5865536580a");
    internal static readonly Dictionary<Guid, string> Items = new()
    {
        [new("479e1f39-94c5-59ed-a1b9-25c41bafe17f")] = "G90 Pistol",
        [new("50dcd0f2-25ee-5db6-95cd-0c379ee97954")] = "G90 Magazine",
        [new("26a8ed38-9177-5ed1-8d84-438c612f60b0")] = "SMG45",
        [new("36ec3512-291f-5a14-86eb-ec86a6b00723")] = "SMG45 Magazine",
        [new("0c4c1b37-c046-5db8-b924-3cf35b3e7244")] = "AR320",
        [new("e4903b29-f955-52ce-b005-1acacf2273bf")] = "AR320 Magazine",
        [new("53739a2b-20a2-507c-9f60-536cb662cad1")] = "SR500",
        [new("2751ae5a-18d6-578a-9a78-b6d2c5fd0ff3")] = "SR500 Magazine",
        [new("a415ca0a-5373-5b1b-8e4a-5c4f611db117")] = "BRR800",
        [new("dc58bf36-9b57-5b63-a960-6cc113117521")] = "BRR Ammo Box",
        [new("7a5d4aae-0cf7-571a-a057-f69c09cca170")] = "BRR1800"
    };

    internal static readonly Dictionary<Guid, Guid> Projectiles = new()
    {
        [new("28463681-cf29-52f9-baec-63c05c117b71")] = new("5aff4bea-667c-478f-81ab-e72bbb38c97b"),
        [new("41d509b7-2913-50cd-9fa1-60ee0538672f")] = new("12953d5b-2c87-4f9b-8375-edbe4b25fbdb"),
        [new("b8738fe8-7ec7-5e16-9a8d-ac98199806c4")] = new("12953d5b-2c87-4f9b-8375-edbe4b25fbdb"),
        [new("6b065c86-d41c-5365-af7e-f3d97bcf5fe5")] = new("12953d5b-2c87-4f9b-8375-edbe4b25fbdb"),
        [new("269fa5a2-9ea2-5f38-8010-55760e14186b")] = new("12953d5b-2c87-4f9b-8375-edbe4b25fbdb"),
        [new("4e80de99-df08-5cdc-8f8e-ecf3445c0ea2")] = new("fabc1224-4378-4225-9f95-2a46ea54244e")
    };
}
