$alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'
$bytes = New-Object byte[] 12
$random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $random.GetBytes($bytes)
}
finally {
    $random.Dispose()
}

# The 32-character alphabet divides 256, so this mapping is unbiased.
$characters = -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
'{0}-{1}-{2}' -f $characters.Substring(0, 4), $characters.Substring(4, 4), $characters.Substring(8, 4)
