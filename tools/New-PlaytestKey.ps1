$alphabet = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789'
$bytes = New-Object byte[] 1
$random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$characters = New-Object System.Text.StringBuilder
try {
    while ($characters.Length -lt 12) {
        $random.GetBytes($bytes)
        if ($bytes[0] -ge 248) {
            continue
        }
        [void]$characters.Append($alphabet[[int]$bytes[0] % $alphabet.Length])
    }
}
finally {
    $random.Dispose()
}

$value = $characters.ToString()
'{0}-{1}-{2}' -f $value.Substring(0, 4), $value.Substring(4, 4), $value.Substring(8, 4)
