using System;
using System.IO;
using System.Linq;
using System.Text;

namespace SuiviDeClasse.Data
{
    public sealed class FileStore
    {
        public const long MaxFileBytes = 200L * 1024 * 1024;
        public const int ChunkBytes = 1024 * 1024;

        private readonly string root;
        private readonly long quotaBytes;
        private readonly object gate = new object();

        public FileStore(string root, long quotaBytes)
        {
            this.root = root;
            this.quotaBytes = quotaBytes;
            Directory.CreateDirectory(root);
        }

        public void Begin(string id, long size)
        {
            Reserve(size);
            lock (gate)
            {
                string part = PartPath(id);
                if (File.Exists(part))
                {
                    File.Delete(part);
                }
                using (File.Create(part))
                {
                }
            }
        }

        public void Resume(string id, long size)
        {
            if (size < 0 || size > MaxFileBytes)
            {
                throw new ArgumentException("Fichier trop volumineux (200 Mo maximum).");
            }
            lock (gate)
            {
                string part = PartPath(id);
                if (!File.Exists(part) && !File.Exists(FinalPath(id)))
                {
                    using (File.Create(part))
                    {
                    }
                }
            }
        }

        public void Reserve(long size)
        {
            if (size < 0 || size > MaxFileBytes)
            {
                throw new ArgumentException("Fichier trop volumineux (200 Mo maximum).");
            }
            lock (gate)
            {
                if (TotalBytes() + size > quotaBytes)
                {
                    throw new InvalidOperationException("Limite de stockage atteinte.");
                }
            }
        }

        public void Chunk(string id, int index, string base64)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            if (bytes.Length > ChunkBytes || index < 0)
            {
                throw new ArgumentException("Morceau invalide.");
            }
            lock (gate)
            {
                using (var stream = new FileStream(PartPath(id), FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    stream.Seek((long)index * ChunkBytes, SeekOrigin.Begin);
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
        }

        public void End(string id, long size)
        {
            lock (gate)
            {
                string part = PartPath(id);
                if (!File.Exists(part))
                {
                    throw new FileNotFoundException("Copie introuvable.");
                }
                if (new FileInfo(part).Length != size)
                {
                    throw new IOException("Copie incomplète.");
                }
                string final = FinalPath(id);
                if (File.Exists(final))
                {
                    File.Delete(final);
                }
                File.Move(part, final);
            }
        }

        public void Abort(string id)
        {
            lock (gate)
            {
                string part = PartPath(id);
                if (File.Exists(part))
                {
                    File.Delete(part);
                }
            }
        }

        public void Delete(string id)
        {
            lock (gate)
            {
                string final = FinalPath(id);
                if (File.Exists(final))
                {
                    File.Delete(final);
                }
            }
        }

        public bool HasFinal(string id)
        {
            lock (gate)
            {
                return File.Exists(FinalPath(id));
            }
        }

        public void Status(string id, out bool complete, out long bytes)
        {
            lock (gate)
            {
                string final = FinalPath(id);
                if (File.Exists(final))
                {
                    complete = true;
                    bytes = new FileInfo(final).Length;
                    return;
                }
                string part = PartPath(id);
                complete = false;
                bytes = File.Exists(part) ? new FileInfo(part).Length : 0;
            }
        }

        public string ReadChunkBase64(string id, int index)
        {
            lock (gate)
            {
                string final = FinalPath(id);
                if (!File.Exists(final))
                {
                    throw new FileNotFoundException("Fichier introuvable.");
                }
                using (var stream = new FileStream(final, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long position = (long)index * ChunkBytes;
                    if (index < 0 || position >= stream.Length)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }
                    stream.Seek(position, SeekOrigin.Begin);
                    int length = (int)Math.Min(ChunkBytes, stream.Length - position);
                    byte[] buffer = new byte[length];
                    int read = 0;
                    while (read < length)
                    {
                        int n = stream.Read(buffer, read, length - read);
                        if (n == 0)
                        {
                            break;
                        }
                        read += n;
                    }
                    return Convert.ToBase64String(buffer, 0, read);
                }
            }
        }

        public string FinalFilePath(string id)
        {
            lock (gate)
            {
                string final = FinalPath(id);
                if (!File.Exists(final))
                {
                    throw new FileNotFoundException("Fichier introuvable.");
                }
                return final;
            }
        }

        public long TotalBytes()
        {
            if (!Directory.Exists(root))
            {
                return 0;
            }
            return Directory.GetFiles(root, "*.bin").Sum(f => new FileInfo(f).Length);
        }

        private string Safe(string id)
        {
            var builder = new StringBuilder();
            foreach (char c in id ?? string.Empty)
            {
                if (char.IsLetterOrDigit(c))
                {
                    builder.Append(c);
                }
            }
            if (builder.Length == 0)
            {
                throw new ArgumentException("Identifiant invalide.");
            }
            return builder.ToString();
        }

        private string FinalPath(string id)
        {
            return Path.Combine(root, Safe(id) + ".bin");
        }

        private string PartPath(string id)
        {
            return FinalPath(id) + ".part";
        }
    }
}
