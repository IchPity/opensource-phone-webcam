namespace PhoneWebcam.Simulator;

/// <summary>The fingerprints of the PCs that may use the simulated phone, one per line in a file.</summary>
internal sealed class PairedPcs(string folder)
{
    private const string FileName = "paired-pcs.txt";

    private readonly string _path = Path.Combine(folder, FileName);
    private readonly HashSet<string> _fingerprints =
        File.Exists(Path.Combine(folder, FileName)) ? [.. File.ReadAllLines(Path.Combine(folder, FileName))] : [];

    public int Count => _fingerprints.Count;

    public bool Contains(byte[] fingerprint) => _fingerprints.Contains(Convert.ToHexStringLower(fingerprint));

    public void Add(byte[] fingerprint) => Save(_fingerprints.Add(Convert.ToHexStringLower(fingerprint)));

    public void Remove(byte[] fingerprint) => Save(_fingerprints.Remove(Convert.ToHexStringLower(fingerprint)));

    public void Clear()
    {
        _fingerprints.Clear();
        Save(true);
    }

    private void Save(bool isChanged)
    {
        if (isChanged)
        {
            File.WriteAllLines(_path, _fingerprints);
        }
    }
}
