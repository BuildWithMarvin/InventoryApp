# Entra ID – API Authentication Testing

## Prerequisites

- Azure CLI installed
- InventoryApp API running locally
- An Entra user with the `Platform.Admin` app role
- `access_as_user` API scope configured

## 1. Sign in to Microsoft Entra ID

```bash
az login --tenant b746f7cf-3dde-4638-843e-ec48df6af3e4 --allow-no-subscriptions
```

## 2. Request an access token

```bash
TOKEN=$(az account get-access-token \
  --scope api://c3a23d66-38bb-4986-a9c9-b5b8589508f6/access_as_user \
  --query accessToken -o tsv)
```

Check token length:

```bash
echo ${#TOKEN}
```

## 3. Access the Secure Platform Admin Endpoint

```bash
curl -i \
  -H "Authorization: Bearer $TOKEN" \
  http://localhost:5080/api/platform/tenants
```

## 4. Expected result

```http
HTTP/1.1 200 OK
```

A successful call means that the API has accepted the access token and access to the protected endpoint has been granted.

