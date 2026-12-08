import java.nio.file.Path;
import java.security.MessageDigest;
import java.util.HexFormat;
import java.util.jar.JarFile;

class VerifyRC1Signer {
    public static void main(String[] args) throws Exception {
        var expected = HexFormat.of().parseHex(args[1]);
        var digest = MessageDigest.getInstance("SHA-256");
        int verified = 0;
        try (var jar = new JarFile(Path.of(args[0]).toFile(), true)) {
            var entries = jar.entries();
            while (entries.hasMoreElements()) {
                var entry = entries.nextElement();
                if (entry.isDirectory() || entry.getName().regionMatches(true, 0, "META-INF/", 0, 9)) continue;
                try (var stream = jar.getInputStream(entry)) {
                    stream.transferTo(java.io.OutputStream.nullOutputStream());
                }
                var signers = entry.getCodeSigners();
                if (signers == null || signers.length != 1 ||
                    !MessageDigest.isEqual(expected, digest.digest(
                        signers[0].getSignerCertPath().getCertificates().get(0).getEncoded()))) {
                    throw new SecurityException("Missing or unexpected upload signer on: " + entry.getName());
                }
                verified++;
            }
        }
        if (verified == 0) throw new SecurityException("No signed bundle payload.");
        System.out.println("Upload certificate SHA-256 verified on " + verified + " payload entries.");
    }
}
