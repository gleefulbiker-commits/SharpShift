$env:SHARPSHIFT_LICENSE_PUBLIC_KEY_PEM = Get-Content -Raw 'C:\secure\license-public-key.pem'
$env:SHARPSHIFT_LICENSE_SIGNING_KEY_PATH = 'sharpshift-test-private'
$env:SHARPSHIFT_LICENSE_STATUS_FILE = 'C:\secure\status.json'
$env:SHARPSHIFT_LICENSE_REDIS_CONNECTION = 'localhost:6379'

dotnet run --project src\SharpShift.Inventory.Licensing.Server